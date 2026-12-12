#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace Basis.Shims.Editor
{
    internal static partial class BasisCilboxScriptScanner
    {
        /// <summary>
        /// Tracks interpreted receivers along reachable IL paths. Method summaries are specific
        /// to their argument origins, so a helper may accept both a native shim and a proxy.
        /// Iterate summaries to a fixed point rather than dropping recursive/helper calls.
        /// </summary>
        private sealed class NetworkFieldAnalysis
        {
            // Origin 1 is an interpreted script. Higher origins identify array/field storage.
            private readonly struct Value : IEquatable<Value>
            {
                private readonly int[] origins;
                public static Value Script => new Value(1);
                public Value(int origin) { origins = new[] { origin }; }
                private Value(int[] origins) { this.origins = origins; }
                public bool IsScript => origins != null && Array.IndexOf(origins, 1) >= 0;
                public IEnumerable<int> Storage => origins ?? Array.Empty<int>();
                public Value Union(Value other)
                {
                    if (Equals(other) || other.origins == null) return this;
                    if (origins == null) return other;
                    return new Value(origins.Union(other.origins).OrderBy(x => x).ToArray());
                }
                public bool Equals(Value other) => (origins ?? Array.Empty<int>()).SequenceEqual(other.origins ?? Array.Empty<int>());
                public override bool Equals(object obj) => obj is Value other && Equals(other);
                public override int GetHashCode() => origins == null ? 0 : origins.Aggregate(17, (hash, origin) => unchecked(hash * 31 + origin));
                public override string ToString() => origins == null ? "" : string.Join(",", origins);
            }

            private sealed class State
            {
                public Value[] Arguments, Locals;
                public int[] Continuations = Array.Empty<int>();
                public readonly List<Value> Stack = new List<Value>();
                public readonly Dictionary<int, Value> Memory = new Dictionary<int, Value>();
                public State Copy()
                {
                    var copy = new State { Arguments = (Value[])Arguments.Clone(), Locals = (Value[])Locals.Clone(), Continuations = Continuations };
                    copy.Stack.AddRange(Stack);
                    MergeMemory(copy.Memory, Memory);
                    return copy;
                }
                public bool Merge(State other)
                {
                    bool changed = false;
                    for (int i = 0; i < Arguments.Length; i++) changed |= MergeValue(ref Arguments[i], other.Arguments[i]);
                    for (int i = 0; i < Locals.Length; i++) changed |= MergeValue(ref Locals[i], other.Locals[i]);
                    // Valid C# IL has the same stack depth at every incoming edge.
                    for (int i = 0; i < Stack.Count && i < other.Stack.Count; i++)
                    {
                        Value value = Stack[i];
                        changed |= MergeValue(ref value, other.Stack[i]);
                        Stack[i] = value;
                    }
                    return MergeMemory(Memory, other.Memory) | changed;
                }
                public Value Pop()
                {
                    if (Stack.Count == 0) return default;
                    int index = Stack.Count - 1;
                    Value value = Stack[index];
                    Stack.RemoveAt(index);
                    return value;
                }
            }

            private sealed class Context
            {
                public MethodBase Method;
                public Value[] Arguments;
                public int Site;
                public readonly Dictionary<int, Value> InputMemory = new Dictionary<int, Value>();
                public readonly Dictionary<int, Value> OutputMemory = new Dictionary<int, Value>();
                public Value Return;
            }

            private readonly Type scriptType;
            private readonly HashSet<string> fields;
            private readonly Dictionary<MethodBase, Dictionary<string, Context>> contexts = new Dictionary<MethodBase, Dictionary<string, Context>>();
            private readonly Dictionary<(MemberInfo, string), int> storage = new Dictionary<(MemberInfo, string), int>();
            private bool changed;

            public NetworkFieldAnalysis(Type scriptType, HashSet<string> fields)
            {
                this.scriptType = scriptType;
                this.fields = fields;
            }

            public void Run()
            {
                const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic |
                                         BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                var holders = new HashSet<Type>();
                for (Type type = scriptType; IsContent(type); type = type.BaseType) holders.Add(type);
                var pending = new Queue<Type>(holders);
                while (pending.Count > 0)
                {
                    Type holder = pending.Dequeue();
                    foreach (Type nested in holder.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                        if (holders.Add(nested)) pending.Enqueue(nested);
                    foreach (MethodBase method in holder.GetMethods(all).Cast<MethodBase>().Concat(holder.GetConstructors(all)))
                    {
                        var arguments = new Value[method.GetParameters().Length + (method.IsStatic ? 0 : 1)];
                        int offset = method.IsStatic ? 0 : 1;
                        if (!method.IsStatic && holder.IsAssignableFrom(scriptType)) arguments[0] = Value.Script;
                        foreach (ParameterInfo parameter in method.GetParameters())
                            arguments[offset + parameter.Position] = TypeValue(parameter.ParameterType);
                        GetContext(method, arguments, new Dictionary<int, Value>());
                    }
                }

                do
                {
                    changed = false;
                    foreach (Context context in contexts.Values.SelectMany(x => x.Values).ToArray()) Analyze(context);
                } while (changed);
            }

            private bool IsContent(Type type)
            {
                if (type == null || type == typeof(Basis.BasisNetworkBehaviour) || type == typeof(object)) return false;
                return type.Assembly == scriptType.Assembly || type.GetCustomAttributes(true).Any(attribute => attribute.GetType().Name == "CilboxableAttribute");
            }

            private Value TypeValue(Type type)
            {
                while (type != null && (type.IsByRef || type.IsPointer)) type = type.GetElementType();
                return type != null && scriptType.IsAssignableFrom(type) ? Value.Script : default;
            }

            private Context GetContext(MethodBase method, Value[] arguments, Dictionary<int, Value> memory, int site = 0)
            {
                if (!contexts.TryGetValue(method, out Dictionary<string, Context> calls))
                    contexts[method] = calls = new Dictionary<string, Context>();
                string key = site + ":" + string.Join(";", arguments.Select(x => x.ToString()));
                if (!calls.TryGetValue(key, out Context context))
                {
                    calls[key] = context = new Context { Method = method, Arguments = arguments, Site = site };
                    changed = true;
                }
                changed |= MergeMemory(context.InputMemory, memory);
                return context;
            }

            private int Storage(MemberInfo member, string location)
            {
                var key = (member, location);
                if (!storage.TryGetValue(key, out int origin)) storage[key] = origin = storage.Count + 2;
                return origin;
            }

            private static bool MergeValue(ref Value value, Value other)
            {
                Value merged = value.Union(other);
                if (value.Equals(merged)) return false;
                value = merged;
                return true;
            }

            private static bool MergeMemory(Dictionary<int, Value> destination, Dictionary<int, Value> source)
            {
                bool changed = false;
                foreach (var entry in source)
                {
                    destination.TryGetValue(entry.Key, out Value value);
                    if (MergeValue(ref value, entry.Value)) { destination[entry.Key] = value; changed = true; }
                }
                return changed;
            }

            private static Value Read(Dictionary<int, Value> memory, int origin) => memory.TryGetValue(origin, out Value value) ? value : default;

            private void Analyze(Context context)
            {
                MethodBody body = context.Method.GetMethodBody();
                byte[] il = body?.GetILAsByteArray();
                if (il == null || il.Length == 0) return;
                var initial = new State { Arguments = (Value[])context.Arguments.Clone(), Locals = new Value[body.LocalVariables.Count] };
                MergeMemory(initial.Memory, context.InputMemory);
                var states = new Dictionary<(int Offset, string Continuation), State>();
                var pending = new Queue<(int Offset, string Continuation)>();
                Action<int, State> enqueue = (target, state) =>
                {
                    if (target < 0 || target >= il.Length) return;
                    var point = (target, string.Join(",", state.Continuations));
                    if (!states.TryGetValue(point, out State existing)) { states[point] = state.Copy(); pending.Enqueue(point); }
                    else if (existing.Merge(state)) pending.Enqueue(point);
                };
                enqueue(0, initial);
                while (pending.Count > 0)
                {
                    var point = pending.Dequeue();
                    int offset = point.Offset, next = offset;
                    State state = states[point].Copy();
                    short key = il[next++];
                    if (key == 0xfe && next < il.Length) key = unchecked((short)(0xfe00 | il[next++]));
                    if (!_opcodes.TryGetValue(key, out OpCode code)) continue;
                    int operand = next, size = OperandSize(code.OperandType, il, operand);
                    if (size < 0 || operand + size > il.Length) continue;
                    next += size;

                    // Exception handlers are alternate paths, never lexical fall-through.
                    foreach (ExceptionHandlingClause handler in body.ExceptionHandlingClauses)
                    {
                        if (offset < handler.TryOffset || offset >= handler.TryOffset + handler.TryLength) continue;
                        State exceptional = state.Copy();
                        exceptional.Continuations = Array.Empty<int>();
                        exceptional.Stack.Clear();
                        if (handler.Flags == ExceptionHandlingClauseOptions.Clause || handler.Flags == ExceptionHandlingClauseOptions.Filter)
                            exceptional.Stack.Add(default);
                        enqueue(handler.Flags == ExceptionHandlingClauseOptions.Filter ? handler.FilterOffset : handler.HandlerOffset, exceptional);
                        if (handler.Flags == ExceptionHandlingClauseOptions.Filter) enqueue(handler.HandlerOffset, exceptional);
                    }

                    if (HandleVariable(code, il, operand, state)) { enqueue(next, state); continue; }
                    if (code == OpCodes.Dup) { state.Stack.Add(state.Stack.Count == 0 ? default : state.Stack[state.Stack.Count - 1]); }
                    else if (code == OpCodes.Pop) state.Pop();
                    else if (code == OpCodes.Ldfld || code == OpCodes.Ldflda || code == OpCodes.Stfld || code == OpCodes.Ldsfld || code == OpCodes.Ldsflda || code == OpCodes.Stsfld)
                    {
                        FieldInfo field = Resolve(context.Method, il, operand) as FieldInfo;
                        bool store = code == OpCodes.Stfld || code == OpCodes.Stsfld;
                        Value value = store ? state.Pop() : default;
                        Value receiver = field != null && !field.IsStatic ? state.Pop() : default;
                        if (field != null)
                        {
                            if (receiver.IsScript && field.DeclaringType == typeof(Basis.BasisNetworkBehaviour) && UnsupportedInheritedNetworkFields.Contains(field.Name))
                                fields.Add(field.Name);
                            int slot = Storage(field, receiver.ToString());
                            if (store) state.Memory[slot] = value;
                            else state.Stack.Add(Read(state.Memory, slot).Union(TypeValue(field.FieldType)));
                        }
                        else if (!store) state.Stack.Add(default);
                    }
                    else if (code == OpCodes.Newarr)
                    {
                        state.Pop();
                        state.Stack.Add(new Value(Storage(context.Method, "array:" + offset + ":" + context.Site)));
                    }
                    else if (code.Name.StartsWith("stelem", StringComparison.Ordinal))
                    {
                        Value value = state.Pop(); state.Pop(); Value array = state.Pop();
                        foreach (int slot in array.Storage) state.Memory[slot] = Read(state.Memory, slot).Union(value);
                    }
                    else if (code.Name.StartsWith("ldelem", StringComparison.Ordinal))
                    {
                        state.Pop(); Value array = state.Pop(), value = default;
                        foreach (int slot in array.Storage) value = value.Union(Read(state.Memory, slot));
                        state.Stack.Add(value);
                    }
                    else if (code == OpCodes.Call || code == OpCodes.Callvirt || code == OpCodes.Newobj)
                    {
                        MethodBase called = Resolve(context.Method, il, operand) as MethodBase;
                        if (called == null) { state.Stack.Clear(); enqueue(next, state); continue; }
                        int instance = called.IsStatic || code == OpCodes.Newobj ? 0 : 1;
                        var arguments = new Value[called.GetParameters().Length + instance];
                        for (int i = arguments.Length - 1; i >= 0; i--) arguments[i] = state.Pop();
                        if (code == OpCodes.Callvirt && instance != 0 && arguments[0].IsScript && called is MethodInfo virtualMethod && virtualMethod.IsVirtual && IsContent(called.DeclaringType))
                        {
                            called = scriptType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                                .FirstOrDefault(candidate => candidate.GetBaseDefinition() == virtualMethod.GetBaseDefinition()) ?? called;
                        }
                        Value value = called is MethodInfo info ? TypeValue(info.ReturnType) : TypeValue(called.DeclaringType);
                        if (IsContent(called.DeclaringType) && code != OpCodes.Newobj)
                        {
                            Context callee = GetContext(called, arguments, state.Memory, Storage(context.Method, "call:" + offset));
                            value = value.Union(callee.Return);
                            MergeMemory(state.Memory, callee.OutputMemory);
                        }
                        if (code == OpCodes.Newobj || called is MethodInfo methodInfo && methodInfo.ReturnType != typeof(void)) state.Stack.Add(value);
                    }
                    else if (code == OpCodes.Castclass || code == OpCodes.Isinst || code == OpCodes.Box || code == OpCodes.Unbox_Any || code == OpCodes.Ldind_Ref)
                    {
                        Value value = state.Pop(); state.Stack.Add(value);
                    }
                    else if (code == OpCodes.Ret)
                    {
                        if (context.Method is MethodInfo info && info.ReturnType != typeof(void)) changed |= MergeValue(ref context.Return, state.Pop());
                        changed |= MergeMemory(context.OutputMemory, state.Memory);
                        continue;
                    }
                    else if (code == OpCodes.Endfinally)
                    {
                        if (state.Continuations.Length > 0)
                        {
                            int target = state.Continuations[0];
                            state.Continuations = state.Continuations.Skip(1).ToArray();
                            enqueue(target, state);
                        }
                        continue;
                    }
                    else if (code.FlowControl == FlowControl.Throw || code == OpCodes.Endfilter) continue;
                    else ApplyStackEffect(code, state);

                    if (code.OperandType == OperandType.InlineSwitch)
                    {
                        int count = BitConverter.ToInt32(il, operand);
                        for (int i = 0; i < count; i++) enqueue(next + BitConverter.ToInt32(il, operand + 4 + i * 4), state);
                    }
                    else if (code.FlowControl == FlowControl.Branch || code.FlowControl == FlowControl.Cond_Branch)
                    {
                        int target = next + (code.OperandType == OperandType.ShortInlineBrTarget ? (sbyte)il[operand] : BitConverter.ToInt32(il, operand));
                        if (code == OpCodes.Leave || code == OpCodes.Leave_S)
                        {
                            int[] finalizers = body.ExceptionHandlingClauses.Cast<ExceptionHandlingClause>()
                                .Where(handler => handler.Flags == ExceptionHandlingClauseOptions.Finally &&
                                    offset >= handler.TryOffset && offset < handler.TryOffset + handler.TryLength &&
                                    (target < handler.TryOffset || target >= handler.TryOffset + handler.TryLength))
                                .OrderBy(handler => handler.TryLength).Select(handler => handler.HandlerOffset).ToArray();
                            if (finalizers.Length > 0)
                            {
                                state.Continuations = finalizers.Skip(1).Concat(new[] { target }).ToArray();
                                enqueue(finalizers[0], state);
                                continue;
                            }
                        }
                        enqueue(target, state);
                        if (code.FlowControl == FlowControl.Branch) continue;
                    }
                    enqueue(next, state);
                }
            }

            private static MemberInfo Resolve(MethodBase method, byte[] il, int operand)
            {
                try
                {
                    return method.Module.ResolveMember(BitConverter.ToInt32(il, operand),
                        method.DeclaringType?.IsGenericType == true ? method.DeclaringType.GetGenericArguments() : null,
                        method.IsGenericMethod ? method.GetGenericArguments() : null);
                }
                catch (ArgumentException) { return null; }
            }

            private static bool HandleVariable(OpCode code, byte[] il, int operand, State state)
            {
                string name = code.Name;
                bool argument = name.StartsWith("ldarg", StringComparison.Ordinal) || name.StartsWith("starg", StringComparison.Ordinal);
                bool local = name.StartsWith("ldloc", StringComparison.Ordinal) || name.StartsWith("stloc", StringComparison.Ordinal);
                if (!argument && !local) return false;
                Value[] values = argument ? state.Arguments : state.Locals;
                char last = name[name.Length - 1];
                int index = last >= '0' && last <= '3' ? last - '0' : code.OperandType == OperandType.ShortInlineVar ? il[operand] : BitConverter.ToUInt16(il, operand);
                if (name.StartsWith("st", StringComparison.Ordinal))
                {
                    Value value = state.Pop();
                    if (index < values.Length) values[index] = value;
                }
                else state.Stack.Add(index < values.Length ? values[index] : default);
                return true;
            }

            private static void ApplyStackEffect(OpCode code, State state)
            {
                // Calls/returns and variable stack effects are handled above. The remaining
                // instructions cannot introduce an interpreted receiver.
                string pop = code.StackBehaviourPop.ToString(), push = code.StackBehaviourPush.ToString();
                int pops = pop == "Pop0" ? 0 : pop.Split('_').Length;
                for (int i = 0; i < pops; i++) state.Pop();
                if (push != "Push0")
                    for (int i = 0; i < push.Split('_').Length; i++) state.Stack.Add(default);
                if (code == OpCodes.Leave || code == OpCodes.Leave_S) state.Stack.Clear();
            }
        }
    }
}
#endif
