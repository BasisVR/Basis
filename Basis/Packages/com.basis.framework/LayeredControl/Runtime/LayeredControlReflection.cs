using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;

namespace Basis.Scripts.LayeredControl
{
    /// Reading and writing members along an accessor path, with type coercion.
    // Statics are immutable (accessor constants): nothing to reset between play sessions.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class LayeredControlReflection
    {
        private const BindingFlags MemberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// Paths through Renderer.sharedMaterials / sharedMaterial are not allowed: they would edit or replace
        /// materials that other renderers (and assets) share. Use materials / material instead.
        public static void ThrowIfSharedMaterials(object container, ControlledAccessor step)
        {
            if (container is Renderer && step.type == ControlledAccessorType.Property
                && (step.name == "sharedMaterials" || step.name == "sharedMaterial"))
            {
                throw new InvalidOperationException($"writing through Renderer.{step.name} is not allowed, use {(step.name == "sharedMaterials" ? "materials" : "material")} instead");
            }
        }

        /// Internally, writes to renderer.materials / renderer.material go through the shared setters, which store
        /// exactly what we give them: the array read from renderer.materials (already per-renderer instances, with
        /// one slot changed), or a source material that CreateMaterialCopy has Unity instantiate right after.
        public static ControlledAccessor WriteStep(object container, ControlledAccessor step)
        {
            if (container is Renderer && step.type == ControlledAccessorType.Property)
            {
                if (step.name == "materials") return SharedMaterialsStep;
                if (step.name == "material") return SharedMaterialStep;
            }
            return step;
        }

        private static readonly ControlledAccessor SharedMaterialsStep = new ControlledAccessor { type = ControlledAccessorType.Property, name = "sharedMaterials" };
        private static readonly ControlledAccessor SharedMaterialStep = new ControlledAccessor { type = ControlledAccessorType.Property, name = "sharedMaterial" };

        /// A baked accessor step: everything that can be looked up once (member info, element type, blend shape index,
        /// shader property id) is resolved when the step is first used and reused after that, so a write does no
        /// reflection lookups. It stays valid while the step and the type of the container stay the same; a blend shape
        /// is also re-resolved when the mesh changes. Owned by one ControlledProperty step (see ControlledProperty).
        public sealed class StepPlan
        {
            public ControlledAccessorType type;
            public string name;
            public int index;
            public Type containerType;

            public FieldInfo field;
            public PropertyInfo property;   // Property accessor, or the indexer of an Index accessor
            public Type valueType;          // what a written value is coerced to
            public bool isArray;
            public bool isList;
            public IMemberAccess access;   // compiled getter/setter of the field or property; null = use FieldInfo/PropertyInfo

            public Mesh mesh;               // BlendShape: the mesh the index was resolved against
            public int blendIndex;

            public int shaderId;            // ShaderProperty
            private Dictionary<Shader, UnityEngine.Rendering.ShaderPropertyType> _shaderTypes;

            public bool Matches(object container, ControlledAccessor step)
            {
                return containerType == container.GetType()
                       && type == step.type && index == step.index
                       && (ReferenceEquals(name, step.name) || name == step.name);
            }

            public UnityEngine.Rendering.ShaderPropertyType ShaderType(Material material)
            {
                var shader = material.shader;
                _shaderTypes ??= new Dictionary<Shader, UnityEngine.Rendering.ShaderPropertyType>();
                if (!_shaderTypes.TryGetValue(shader, out var type))
                {
                    type = shader.GetPropertyType(shader.FindPropertyIndex(name));
                    _shaderTypes[shader] = type;
                }
                return type;
            }
        }

        /// The plan of this step for this container, resolving it if there is none yet or it no longer applies.
        public static StepPlan PlanFor(ref StepPlan plan, object container, ControlledAccessor step)
        {
            if (plan != null && plan.Matches(container, step))
            {
                // A blend shape index belongs to a mesh.
                if (step.type != ControlledAccessorType.BlendShape || ReferenceEquals(plan.mesh, ((SkinnedMeshRenderer)container).sharedMesh)) return plan;
            }
            plan = Resolve(container, step);
            return plan;
        }

        /// WriteMember for a number written to a blend shape.
        public static void WriteBlendShape(SkinnedMeshRenderer smr, ControlledAccessor step, float weight, ref StepPlan plan)
        {
            smr.SetBlendShapeWeight(PlanFor(ref plan, smr, step).blendIndex, weight);
        }

        private static StepPlan Resolve(object container, ControlledAccessor step)
        {
            var type = container.GetType();
            var plan = new StepPlan { type = step.type, name = step.name, index = step.index, containerType = type };
            switch (step.type)
            {
                case ControlledAccessorType.Field:
                    plan.field = FindField(type, step.name);
                    plan.valueType = plan.field.FieldType;
                    plan.access = AccessFor(type, plan.field);
                    break;
                case ControlledAccessorType.Property:
                    plan.property = FindProperty(type, step.name);
                    plan.valueType = plan.property.PropertyType;
                    plan.access = AccessFor(type, plan.property);
                    break;
                case ControlledAccessorType.Index:
                    if (container is Array)
                    {
                        plan.isArray = true;
                        plan.valueType = type.GetElementType();
                    }
                    else if (container is IList && ListElementType(type) is Type elementType)
                    {
                        plan.isList = true;
                        plan.valueType = elementType;
                    }
                    else
                    {
                        plan.property = FindIndexer(type);
                        plan.valueType = plan.property.PropertyType;
                    }
                    break;
                case ControlledAccessorType.ShaderProperty:
                    plan.shaderId = Shader.PropertyToID(step.name);
                    break;
                case ControlledAccessorType.BlendShape:
                {
                    var smr = AsSkinnedMeshRenderer(container);
                    plan.mesh = smr.sharedMesh;
                    plan.blendIndex = BlendShapeIndex(smr, step.name);
                    break;
                }
            }
            return plan;
        }

        public static object Read(object container, ControlledAccessor step, ref StepPlan plan)
        {
            var p = PlanFor(ref plan, container, step);
            switch (step.type)
            {
                case ControlledAccessorType.Field:
                    return p.access != null ? p.access.Get(container) : p.field.GetValue(container);
                case ControlledAccessorType.Property:
                    return p.access != null && p.access.CanGet ? p.access.Get(container) : p.property.GetValue(container);
                case ControlledAccessorType.Index:
                    if (container is IList list) return list[step.index];
                    return p.property.GetValue(container, new object[] { step.index });
                case ControlledAccessorType.ShaderProperty:
                    return GetShaderValue(container is Renderer r ? r.sharedMaterial : (Material)container, p);
                case ControlledAccessorType.BlendShape:
                    return ((SkinnedMeshRenderer)container).GetBlendShapeWeight(p.blendIndex);
                case ControlledAccessorType.Toggle:
                    return GetToggleState((Component)container);
                default:
                    throw new InvalidOperationException($"unknown accessor type {step.type}");
            }
        }

        /// Writes a layer value. Fields, properties, bool[] and float[] elements, blend shapes, toggles and shader properties
        /// are written without boxing where the member is in DirectMembers, can be compiled (not under IL2CPP), or needs no reflection.
        public static void WriteMember(object container, ControlledAccessor step, in LayeredValue value, ref StepPlan plan)
        {
            var p = PlanFor(ref plan, container, step);
            switch (step.type)
            {
                case ControlledAccessorType.Field:
                    if (p.access != null) p.access.SetValue(container, value);
                    else p.field.SetValue(container, Coerce(value.Boxed(), p.valueType));
                    break;
                case ControlledAccessorType.Property:
                    if (!p.property.CanWrite) throw new InvalidOperationException($"property {p.containerType.Name}.{step.name} is read-only");
                    if (p.access != null && p.access.CanSet) p.access.SetValue(container, value);
                    else p.property.SetValue(container, Coerce(value.Boxed(), p.valueType));
                    break;
                case ControlledAccessorType.Index:
                    if (container is bool[] flags && value.Type == ControlValueType.Bool) flags[step.index] = value.Bool;
                    else if (container is float[] floats && value.IsNumber) floats[step.index] = (float)value.Number;
                    else WriteMember(container, step, value.Boxed(), ref plan);
                    break;
                case ControlledAccessorType.ShaderProperty:
                    SetShaderValue((Material)container, p, value);
                    break;
                case ControlledAccessorType.BlendShape:
                    ((SkinnedMeshRenderer)container).SetBlendShapeWeight(p.blendIndex,
                        value.IsNumber ? (float)value.Number : (float)Coerce(value.Boxed(), typeof(float)));
                    break;
                case ControlledAccessorType.Toggle:
                    SetToggleState((Component)container,
                        value.Type == ControlValueType.Bool ? value.Bool : (bool)Coerce(value.Boxed(), typeof(bool)));
                    break;
                default:
                    throw new InvalidOperationException($"unknown accessor type {step.type}");
            }
        }

        /// Writes an object: a modified copy being stored back, or a value that has no unboxed path.
        public static void WriteMember(object container, ControlledAccessor step, object value, ref StepPlan plan)
        {
            var p = PlanFor(ref plan, container, step);
            switch (step.type)
            {
                case ControlledAccessorType.Field:
                    if (p.access != null) p.access.Set(container, value);
                    else p.field.SetValue(container, Coerce(value, p.valueType));
                    break;
                case ControlledAccessorType.Property:
                    if (!p.property.CanWrite) throw new InvalidOperationException($"property {p.containerType.Name}.{step.name} is read-only");
                    if (p.access != null && p.access.CanSet) p.access.Set(container, value);
                    else p.property.SetValue(container, Coerce(value, p.valueType));
                    break;
                case ControlledAccessorType.Index:
                    if (p.isArray) ((Array)container).SetValue(Coerce(value, p.valueType), step.index);
                    else if (p.isList) ((IList)container)[step.index] = Coerce(value, p.valueType);
                    else p.property.SetValue(container, Coerce(value, p.valueType), new object[] { step.index });
                    break;
                case ControlledAccessorType.ShaderProperty:
                    SetShaderValue((Material)container, p, LayeredValue.From(value));
                    break;
                case ControlledAccessorType.BlendShape:
                    ((SkinnedMeshRenderer)container).SetBlendShapeWeight(p.blendIndex, (float)Coerce(value, typeof(float)));
                    break;
                case ControlledAccessorType.Toggle:
                    SetToggleState((Component)container, (bool)Coerce(value, typeof(bool)));
                    break;
                default:
                    throw new InvalidOperationException($"unknown accessor type {step.type}");
            }
        }

        /// A field or property of a reference type, read and written through delegates (no reflection call and
        /// no boxing of the member's value per access). Values handed to Set are coerced like the reflection path does.
        public interface IMemberAccess
        {
            bool CanGet { get; }
            bool CanSet { get; }
            object Get(object container);
            void Set(object container, object value);
            void SetValue(object container, in LayeredValue value);
        }

        /// The members written most often, with delegates known at build time: unlike CompiledMember, they work under IL2CPP too.
        /// Used on every platform, so that the same code runs everywhere. Keyed by the type that declares the member.
        public static readonly Dictionary<(Type, string), IMemberAccess> DirectMembers = new Dictionary<(Type, string), IMemberAccess>
        {
            { (typeof(Transform), nameof(Transform.position)), new DelegateAccess<Transform, Vector3>(t => t.position, (t, v) => t.position = v) },
            { (typeof(Transform), nameof(Transform.localPosition)), new DelegateAccess<Transform, Vector3>(t => t.localPosition, (t, v) => t.localPosition = v) },
            { (typeof(Transform), nameof(Transform.rotation)), new DelegateAccess<Transform, Quaternion>(t => t.rotation, (t, v) => t.rotation = v) },
            { (typeof(Transform), nameof(Transform.localRotation)), new DelegateAccess<Transform, Quaternion>(t => t.localRotation, (t, v) => t.localRotation = v) },
            { (typeof(Transform), nameof(Transform.localScale)), new DelegateAccess<Transform, Vector3>(t => t.localScale, (t, v) => t.localScale = v) },
        };

        /// The access of a member: from DirectMembers, or else compiled. null = use reflection.
        public static IMemberAccess AccessFor(Type containerType, MemberInfo member)
        {
            return DirectMembers.TryGetValue((member.DeclaringType, member.Name), out var direct) ? direct : CompiledMember.TryCreate(containerType, member);
        }

        public static class CompiledMember
        {
            /// null when the member cannot or should not be compiled: a struct container (the write would land in a copy),
            /// a read-only field, an IL2CPP player (no run-time code generation), or anything that fails to compile.
            public static IMemberAccess TryCreate(Type containerType, MemberInfo member)
            {
#if ENABLE_IL2CPP
                return null;
#else
                try
                {
                    if (containerType.IsValueType) return null;
                    var declaring = member.DeclaringType;
                    if (declaring == null || declaring.IsValueType || declaring.ContainsGenericParameters) return null;

                    Type valueType;
                    if (member is FieldInfo field)
                    {
                        if (field.IsInitOnly || field.IsLiteral) return null;
                        valueType = field.FieldType;
                    }
                    else if (member is PropertyInfo property)
                    {
                        if (property.GetIndexParameters().Length != 0) return null;
                        valueType = property.PropertyType;
                    }
                    else return null;
                    if (valueType.IsByRef || valueType.IsPointer || valueType.ContainsGenericParameters) return null;

                    return (IMemberAccess)Activator.CreateInstance(typeof(DelegateAccess<,>).MakeGenericType(declaring, valueType), member);
                }
                catch (Exception)
                {
                    return null; // the reflection path stays available
                }
#endif
            }
        }

        public sealed class DelegateAccess<TTarget, TValue> : IMemberAccess where TTarget : class
        {
            private readonly Func<TTarget, TValue> _get;
            private readonly Action<TTarget, TValue> _set;

            public DelegateAccess(Func<TTarget, TValue> get, Action<TTarget, TValue> set)
            {
                _get = get;
                _set = set;
            }

#if !ENABLE_IL2CPP
            public DelegateAccess(MemberInfo member)
            {
                var target = Expression.Parameter(typeof(TTarget), "target");
                var value = Expression.Parameter(typeof(TValue), "value");
                Expression access;
                var canGet = true;
                var canSet = true;
                if (member is FieldInfo field)
                {
                    access = Expression.Field(target, field);
                }
                else
                {
                    var property = (PropertyInfo)member;
                    canGet = property.GetGetMethod(true) != null;
                    canSet = property.GetSetMethod(true) != null;
                    access = Expression.Property(target, property);
                }
                if (canGet) _get = Expression.Lambda<Func<TTarget, TValue>>(access, target).Compile();
                if (canSet) _set = Expression.Lambda<Action<TTarget, TValue>>(Expression.Assign(access, value), target, value).Compile();
            }
#endif

            public bool CanGet => _get != null;
            public bool CanSet => _set != null;
            public object Get(object container) => _get((TTarget)container);

            public void Set(object container, object value)
            {
                _set((TTarget)container, value is TValue exact ? exact : (TValue)Coerce(value, typeof(TValue)));
            }

            public void SetValue(object container, in LayeredValue value)
            {
                LayeredValueConverters.Ensure();
                var read = LayeredValueAs<TValue>.Read;
                if (read != null && read(value, out var typed)) _set((TTarget)container, typed);
                else Set(container, value.Boxed());
            }
        }

        private static SkinnedMeshRenderer AsSkinnedMeshRenderer(object container)
        {
            if (container is SkinnedMeshRenderer smr) return smr;
            throw new InvalidOperationException($"a blend shape needs a SkinnedMeshRenderer, not {container.GetType().Name}");
        }

        private static int BlendShapeIndex(SkinnedMeshRenderer smr, string name)
        {
            var mesh = smr.sharedMesh;
            if (mesh == null) throw new InvalidOperationException("the SkinnedMeshRenderer has no mesh");
            var index = mesh.GetBlendShapeIndex(name);
            if (index < 0) throw new InvalidOperationException($"mesh '{mesh.name}' has no blend shape '{name}'");
            return index;
        }

        public static bool GetToggleState(Component component)
        {
            switch (component)
            {
                case Transform t: return t.gameObject.activeSelf;
                case UnityEngine.Behaviour b: return b.enabled;
                case Renderer r: return r.enabled;
                case Collider c: return c.enabled;
                case Cloth cl: return cl.enabled;
                case LODGroup l: return l.enabled;
                default: return true; // no enabled state
            }
        }

        public static void SetToggleState(Component component, bool isOn)
        {
            switch (component)
            {
                case Transform t: t.gameObject.SetActive(isOn); break;
                case UnityEngine.Behaviour b: b.enabled = isOn; break;
                // .enabled does not imply Behaviour for these.
                case Renderer r: r.enabled = isOn; break;
                case Collider c: c.enabled = isOn; break;
                case Cloth cl: cl.enabled = isOn; break;
                case LODGroup l: l.enabled = isOn; break;
                default: throw new InvalidOperationException($"{component.GetType().Name} has no enabled state to toggle");
            }
        }

        public static bool HasShaderProperty(Material material, StepPlan plan) => material != null && material.HasProperty(plan.shaderId);

        public static void SetShaderValue(Material material, StepPlan plan, in LayeredValue value)
        {
            if (material == null) throw new InvalidOperationException("the material is null");
            var id = plan.shaderId;
            if (!material.HasProperty(id)) throw new InvalidOperationException($"material '{material.name}' has no shader property '{plan.name}'");
            switch (value.Type)
            {
                case ControlValueType.Null: material.SetTexture(id, null); break;
                case ControlValueType.Object when value.Reference is Texture texture: material.SetTexture(id, texture); break;
                case ControlValueType.Color: material.SetColor(id, value.Color); break;
                case ControlValueType.Vector2: material.SetVector(id, value.Vector2); break;
                case ControlValueType.Vector3: material.SetVector(id, value.Vector3); break;
                case ControlValueType.Vector4:
                case ControlValueType.Quaternion: material.SetVector(id, value.Vector4); break;
                case ControlValueType.Bool: material.SetFloat(id, value.Bool ? 1f : 0f); break;
                case ControlValueType.Float:
                case ControlValueType.Double:
                case ControlValueType.Int:
                    if (plan.ShaderType(material) == UnityEngine.Rendering.ShaderPropertyType.Int) material.SetInteger(id, (int)Math.Round(value.Number, MidpointRounding.AwayFromZero));
                    else material.SetFloat(id, (float)value.Number);
                    break;
                default:
                    throw new InvalidCastException($"cannot write {value.Boxed().GetType().Name} to shader property '{plan.name}'");
            }
        }

        private static object GetShaderValue(Material material, StepPlan plan)
        {
            if (material == null) throw new InvalidOperationException("the material is null");
            var id = plan.shaderId;
            if (!material.HasProperty(id)) throw new InvalidOperationException($"material '{material.name}' has no shader property '{plan.name}'");
            switch (plan.ShaderType(material))
            {
                case UnityEngine.Rendering.ShaderPropertyType.Color: return material.GetColor(id);
                case UnityEngine.Rendering.ShaderPropertyType.Vector: return material.GetVector(id);
                case UnityEngine.Rendering.ShaderPropertyType.Int: return material.GetInteger(id);
                case UnityEngine.Rendering.ShaderPropertyType.Texture: return material.GetTexture(id);
                default: return material.GetFloat(id);
            }
        }

        /// A stable text key for an accessor path, for looking up a property by (target, path).
        public static string PathKey(IList<ControlledAccessor> path)
        {
            var builder = new System.Text.StringBuilder();
            foreach (var step in path) builder.Append((int)step.type).Append(':').Append(step.name).Append(':').Append(step.index).Append('/');
            return builder.ToString();
        }

        public static FieldInfo FindField(Type type, string name)
        {
            // GetField does not return private fields of base classes, so walk the hierarchy.
            for (var t = type; t != null; t = t.BaseType)
            {
                var field = t.GetField(name, MemberFlags | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            throw new MissingFieldException(type.Name, name);
        }

        public static PropertyInfo FindProperty(Type type, string name)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var property = t.GetProperty(name, MemberFlags | BindingFlags.DeclaredOnly);
                if (property != null && property.GetIndexParameters().Length == 0) return property;
            }
            throw new MissingMemberException(type.Name, name);
        }

        public static PropertyInfo FindIndexer(Type type)
        {
            foreach (var property in type.GetProperties(MemberFlags))
            {
                var parameters = property.GetIndexParameters();
                if (parameters.Length == 1 && parameters[0].ParameterType == typeof(int)) return property;
            }
            throw new MissingMemberException(type.Name, "this[int]");
        }

        public static Type ListElementType(Type type)
        {
            foreach (var i in type.GetInterfaces())
            {
                if (i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IList<>)) return i.GetGenericArguments()[0];
            }
            return null;
        }

        // Allows e.g. a double or int value to be written into a float member.
        public static object Coerce(object value, Type targetType)
        {
            if (value == null)
            {
                if (targetType.IsValueType && Nullable.GetUnderlyingType(targetType) == null)
                    throw new InvalidCastException($"cannot assign null to {targetType.Name}");
                return null;
            }
            if (targetType.IsInstanceOfType(value)) return value;
            if (targetType.IsEnum)
            {
                return value is string s ? Enum.Parse(targetType, s) : Enum.ToObject(targetType, value);
            }
            if (value is IConvertible && typeof(IConvertible).IsAssignableFrom(targetType))
            {
                return Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
            }
            throw new InvalidCastException($"cannot assign {value.GetType().Name} to {targetType.Name}");
        }
    }
}
