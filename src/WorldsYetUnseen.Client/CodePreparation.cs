using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace WorldsYetUnseen.Client;

/// <summary>Compiles code in the background before its first use would hold a frame.</summary>
/// <remarks>
/// The walk follows direct calls into this game, the engine and its native bindings, nearest calls first. Calls through
/// interfaces and delegates are not followed. A method that is missed compiles on first use as before.
/// </remarks>
internal static class CodePreparation
{
    private const BindingFlags Declared = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string[] Owned = ["WorldsYetUnseen", "Groundwork.", "TerraFX."];
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("WYU_PREPARE_CODE") != "off";

    /// <summary>Prepares everything that <paramref name="roots"/> call, without the named methods and what only they call.</summary>
    internal static Task StartAsync(Func<IEnumerable<MethodBase>> roots, Func<MethodBase, bool> skip, CancellationToken token) =>
        !Enabled || !RuntimeFeature.IsDynamicCodeCompiled ? Task.CompletedTask : Task.Run(() =>
        {
            var started = BiomeMeasurements.Start();
            var methods = FindMethods(roots(), skip);
            var prepared = Prepare(methods, token);
            BiomeMeasurements.Write("prepare-code", started);
            return prepared;
        }, CancellationToken.None);

    /// <returns>The number of methods that were handled before a cancellation.</returns>
    internal static int Prepare(IEnumerable<MethodBase> methods, CancellationToken token)
    {
        var count = 0;
        foreach (var method in methods)
        {
            if (token.IsCancellationRequested)
                break;
            count++;
            try
            {
                var type = method.DeclaringType!.GetGenericArguments();
                var own = method.IsGenericMethod ? method.GetGenericArguments() : [];
                if (type.Length + own.Length == 0)
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
                else
                    RuntimeHelpers.PrepareMethod(method.MethodHandle, [.. type.Concat(own).Select(static argument => argument.TypeHandle)]);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // Preparation is optional. The first call reports a real failure.
            }
        }
        return count;
    }

    internal static List<MethodBase> FindMethods(IEnumerable<MethodBase> roots, Func<MethodBase, bool> skip)
    {
        var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(static field => (OpCode)field.GetValue(null)!).ToDictionary(static code => code.Value);
        var known = new HashSet<MethodBase>();
        var found = new List<MethodBase>();
        using var next = roots.GetEnumerator();
        // The list grows while it is read, so near calls come before far ones. A root waits until the one before is complete.
        for (var index = 0; ; index++)
        {
            while (index == found.Count && next.MoveNext())
                Add(next.Current);
            if (index == found.Count)
                break;
            var method = found[index];
            foreach (var token in ReadCalls(method.GetMethodBody()?.GetILAsByteArray() ?? [], opcodes))
            {
                try
                {
                    if (method.Module.ResolveMethod(token, method.DeclaringType!.GetGenericArguments(),
                        method.IsGenericMethod ? method.GetGenericArguments() : null) is { } call && !skip(call))
                        Add(call);
                }
                catch (Exception error) when (error is ArgumentException or TypeLoadException or MissingMethodException or IOException)
                {
                    // An unresolved call compiles on first use.
                }
            }
        }
        return found;

        void Add(MethodBase method)
        {
            if (method is not { IsAbstract: false, ContainsGenericParameters: false, DeclaringType: { } type } ||
                !IsOwned(method, type) || !known.Add(method))
                return;
            found.Add(method);
            if (method.GetCustomAttribute<StateMachineAttribute>() is { StateMachineType: { ContainsGenericParameters: false } machine })
                foreach (var step in machine.GetMethods(Declared))
                    Add(step);
        }
    }

    // Framework code ships compiled, except where it is instantiated over a value type of ours.
    private static bool IsOwned(MethodBase method, Type type) => IsOwned(type.Assembly) ||
        type.GetGenericArguments().Concat(method.IsGenericMethod ? method.GetGenericArguments() : [])
            .Any(static argument => argument.IsValueType && IsOwned(argument.Assembly));

    private static bool IsOwned(Assembly assembly) => assembly.GetName().Name is { } name &&
        Array.Exists(Owned, prefix => name.StartsWith(prefix, StringComparison.Ordinal));

    private static List<int> ReadCalls(byte[] il, Dictionary<short, OpCode> opcodes)
    {
        var calls = new List<int>();
        for (var at = 0; at < il.Length;)
        {
            short value = il[at++];
            if (value == 0xfe)
                value = unchecked((short)(0xfe00 | il[at++]));
            var operand = opcodes[value].OperandType;
            if (operand == OperandType.InlineMethod)
                calls.Add(BitConverter.ToInt32(il, at));
            at += operand switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
                _ => 4,
            };
        }
        return calls;
    }
}
