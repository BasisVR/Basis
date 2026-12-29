using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Cilbox
{
	/// <summary>
	/// JsonUtility for scripts: their own data, plain data of .NET and the engine, never an object of the client or a stored call.
	/// JsonUtility follows the declared types of the fields, so the type of the object decides everything it reaches.
	/// </summary>
	[Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
	internal static class CilboxJson
	{
		private static readonly ConcurrentDictionary<Type, bool> plain = new ConcurrentDictionary<Type, bool>();
		private static readonly ConcurrentDictionary<Type, bool> withoutEvents = new ConcurrentDictionary<Type, bool>();
		private static readonly ConcurrentDictionary<string, Type[]> named = new ConcurrentDictionary<string, Type[]>(StringComparer.Ordinal);
		// How an event without stored calls is written. It stays, so approved content keeps its approval.
		private const string NoCalls = "{\"m_PersistentCalls\":{\"m_Calls\":[]}}";
		private static int told;

		internal static bool IsRedirect(Type declaringType, string name)
		{
			return declaringType == typeof(JsonUtility) && (name == nameof(JsonUtility.ToJson) || name == nameof(JsonUtility.FromJson) || name == nameof(JsonUtility.FromJsonOverwrite));
		}

		/// <param name="generic">The type argument, or null for a method without one.</param>
		internal static MethodInfo Resolve(string name, int parameters, Type generic)
		{
			foreach (MethodInfo method in typeof(CilboxJson).GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
			{
				if (method.Name == name && method.GetParameters().Length == parameters && method.IsGenericMethodDefinition == (generic != null))
				{
					return generic == null ? method : method.MakeGenericMethod(generic);
				}
			}
			return null;
		}

		private static string ToJson(object obj) => ToJson(obj, false);

		private static string ToJson(object obj, bool prettyPrint)
		{
			return Allowed(obj) ? JsonUtility.ToJson(obj, prettyPrint) : "{}";
		}

		private static T FromJson<T>(string json)
		{
			return HoldsNoEvents(typeof(T)) ? JsonUtility.FromJson<T>(json) : default;
		}

		private static object FromJson(string json, Type type)
		{
			return type == null || HoldsNoEvents(type) ? JsonUtility.FromJson(json, type) : null;
		}

		private static void FromJsonOverwrite(string json, object objectToOverwrite)
		{
			// The objects of the interpreter keep what they were built with.
			if (!(objectToOverwrite is CilboxProxy) && !(objectToOverwrite is CilboxHeapInstance) && Allowed(objectToOverwrite))
			{
				JsonUtility.FromJsonOverwrite(json, objectToOverwrite);
			}
		}

		private static bool Allowed(object obj)
		{
			if (obj == null || obj is CilboxProxy || obj is CilboxHeapInstance)
			{
				return true;
			}
			if (!(obj is UnityEngine.Object) && plain.GetOrAdd(obj.GetType(), type => Plain(type, true, new HashSet<Type>())))
			{
				return true;
			}
			if (System.Threading.Interlocked.Exchange(ref told, 1) == 0)
			{
				Debug.LogWarning("[Cilbox] A script asked for the JSON of an object that is not plain data. It gets an empty one.");
			}
			return false;
		}

		private static bool HoldsNoEvents(Type type)
		{
			return withoutEvents.GetOrAdd(type, key => Plain(key, false, new HashSet<Type>()));
		}

		/// <summary>
		/// Empties the events in the stored fields of a script. A stored call is part of a component, where content control sees it.
		/// </summary>
		internal static void CleanStored(CilboxProxy proxy)
		{
			if (string.IsNullOrEmpty(proxy.serializedObjectData))
			{
				return;
			}
			try
			{
				SerializedProxy stored = SerializedProxy.DeserializeString(proxy.serializedObjectData);
				bool changed = false;
				foreach (SerializedProxyField field in stored.fields)
				{
					changed |= CleanStored(field);
				}
				if (changed)
				{
					proxy.serializedObjectData = stored.SerializeString();
				}
			}
			catch (Exception e)
			{
				// The interpreter does not start a script without stored fields.
				proxy.serializedObjectData = null;
				Debug.LogWarning($"[Cilbox] The stored fields of a script could not be read. It stays off. ({e.GetType().Name})");
			}
		}

		private static bool CleanStored(SerializedProxyField field)
		{
			bool changed = false;
			if (field.arrayElements != null)
			{
				foreach (SerializedProxyField element in field.arrayElements)
				{
					changed |= element != null && CleanStored(element);
				}
			}
			if ((ProxyFieldType)field.fieldType == ProxyFieldType.Json && field.data != "{}" && field.data != NoCalls && !StoredTypeHoldsNoEvents(field.elementType))
			{
				field.data = "{}";
				changed = true;
			}
			return changed;
		}

		/// <summary>Reads the type as the interpreter does. An unknown one counts as holding events.</summary>
		private static bool StoredTypeHoldsNoEvents(SerializedTypeDescriptor stored)
		{
			if (stored == null)
			{
				return false;
			}
			// The interpreter takes the underlying type instead of the type itself.
			if (stored.underlyingType != null)
			{
				return StoredTypeHoldsNoEvents(stored.underlyingType);
			}
			Type[] used = Named(stored.IsGeneric ? stored.genericName : stored.typeName);
			if (used.Length == 0 || !HoldNoEvents(used) || !HoldNoEvents(Named(stored.typeName)))
			{
				return false;
			}
			if (stored.IsGeneric)
			{
				foreach (SerializedTypeDescriptor argument in stored.genericArgs)
				{
					if (!StoredTypeHoldsNoEvents(argument))
					{
						return false;
					}
				}
			}
			return true;
		}

		private static bool HoldNoEvents(Type[] types)
		{
			foreach (Type type in types)
			{
				if (!HoldsNoEvents(type))
				{
					return false;
				}
			}
			return true;
		}

		private static Type[] Named(string name)
		{
			name = name?.TrimEnd('[', ']', ',');
			return string.IsNullOrEmpty(name) ? Type.EmptyTypes : named.GetOrAdd(name, Find);
		}

		private static Type[] Find(string name)
		{
			List<Type> found = new List<Type>();
			try
			{
				foreach (Assembly assembly in UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies())
				{
					Type type = assembly.GetType(name, false);
					if (type != null)
					{
						found.Add(type);
					}
				}
			}
			catch (Exception)
			{
				return Type.EmptyTypes;
			}
			return found.ToArray();
		}

		/// <param name="ownData">Whether objects of the client and the interpreter are refused too.</param>
		private static bool Plain(Type type, bool ownData, HashSet<Type> seen)
		{
			while (type.HasElementType)
			{
				type = type.GetElementType();
			}
			if (typeof(UnityEngine.Events.UnityEventBase).IsAssignableFrom(type))
			{
				return false;
			}
			if (type.IsPrimitive || type.IsEnum || type.IsGenericParameter || type == typeof(string) || type == typeof(object) || !seen.Add(type))
			{
				return true;
			}
			if (ownData && (type.Assembly == typeof(CilboxProxy).Assembly || (CilboxBasisCommon.ClientType(type) && !(type.IsValueType && CilboxBasisCommon.ContentType(type)))))
			{
				return false;
			}
			// A field of this kind is written as a number that refers to the object.
			if (typeof(UnityEngine.Object).IsAssignableFrom(type))
			{
				return true;
			}
			if (type.IsGenericType)
			{
				foreach (Type argument in type.GetGenericArguments())
				{
					if (!Plain(argument, ownData, seen))
					{
						return false;
					}
				}
			}
			for (Type part = type; part != null && part != typeof(object); part = part.BaseType)
			{
				foreach (FieldInfo field in part.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				{
					if (field.IsDefined(typeof(SerializeReference), false))
					{
						return false;
					}
					if ((field.IsPublic || field.IsDefined(typeof(SerializeField), false)) && !Plain(field.FieldType, ownData, seen))
					{
						return false;
					}
				}
			}
			return true;
		}
	}
}
