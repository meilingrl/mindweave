using System.Reflection;
using System.Reflection.Emit;

namespace Mindweave.Architecture.Tests;

/// <summary>
/// Every type a compiled type uses, read from the assembly rather than from the source text (health check P6-1): its base
/// type and interfaces, fields, properties, events, method and constructor signatures, local variables, and every type,
/// method and field its method bodies refer to. A name written relative (<c>Infrastructure.Hosting.AppPaths</c> inside
/// <c>namespace Mindweave.Desktop</c>), a <c>global using</c> or a <c>var</c> is seen the same way as a full name, and so
/// is the return and parameter types of every method it calls (a property read through <c>var</c>).
/// Nested and compiler-generated types (lambdas, async state machines) count for the type that declares them.
/// </summary>
internal static class TypeUse
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    /// <summary>The outermost type that declares <paramref name="type"/>: a lambda's closure belongs to its class.</summary>
    public static Type Outermost(Type type)
    {
        while (type.DeclaringType is { } outer)
        {
            type = outer;
        }

        return type;
    }

    /// <summary>The types <paramref name="type"/> and every type nested in it (closures, state machines) use.</summary>
    public static IEnumerable<Type> WithNested(Type type) =>
        type.GetNestedTypes(All).SelectMany(WithNested).Concat(Of(type)).Distinct();

    /// <summary>The types <paramref name="type"/> uses, with generic arguments and element types taken apart.</summary>
    public static IEnumerable<Type> Of(Type type)
    {
        var found = new HashSet<Type>();
        void Add(Type? used)
        {
            if (used is null || used.IsGenericParameter || !found.Add(used))
            {
                return;
            }

            if (used.HasElementType)
            {
                Add(used.GetElementType());
            }

            if (used.IsGenericType)
            {
                foreach (var argument in used.GetGenericArguments())
                {
                    Add(argument);
                }

                Add(used.GetGenericTypeDefinition());
            }
        }

        Add(type.BaseType);
        foreach (var contract in type.GetInterfaces())
        {
            Add(contract);
        }

        foreach (var field in type.GetFields(All))
        {
            Add(field.FieldType);
        }

        foreach (var property in type.GetProperties(All))
        {
            Add(property.PropertyType);
        }

        foreach (var e in type.GetEvents(All))
        {
            Add(e.EventHandlerType);
        }

        foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
        {
            if (method is MethodInfo info)
            {
                Add(info.ReturnType);
            }

            foreach (var parameter in method.GetParameters())
            {
                Add(parameter.ParameterType);
            }

            foreach (var used in InBody(method))
            {
                Add(used);
            }
        }

        return found;
    }

    /// <summary>Local variables and the declaring types of every type, method and field token in the method's IL.</summary>
    private static IEnumerable<Type> InBody(MethodBase method)
    {
        MethodBody? body;
        try
        {
            body = method.GetMethodBody();
        }
        catch (BadImageFormatException)
        {
            yield break;
        }

        if (body is null)
        {
            yield break;
        }

        foreach (var local in body.LocalVariables)
        {
            yield return local.LocalType;
        }

        var il = body.GetILAsByteArray() ?? [];
        var module = method.Module;
        var typeArguments = method.DeclaringType is { IsGenericType: true } owner ? owner.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        var at = 0;
        while (at < il.Length)
        {
            OpCode code;
            if (il[at] == 0xFE)
            {
                code = OpCodesByValue[unchecked((short)(0xFE00 | il[at + 1]))];
                at += 2;
            }
            else
            {
                code = OpCodesByValue[il[at]];
                at += 1;
            }

            var operand = OperandSize(code, il, at);
            if (code.OperandType is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok)
            {
                var token = BitConverter.ToInt32(il, at);
                foreach (var used in Resolve(module, token, typeArguments, methodArguments))
                {
                    yield return used;
                }
            }

            at += operand;
        }
    }

    private static IEnumerable<Type> Resolve(Module module, int token, Type[]? typeArguments, Type[]? methodArguments)
    {
        MemberInfo? member;
        try
        {
            member = module.ResolveMember(token, typeArguments, methodArguments);
        }
        catch (ArgumentException)
        {
            yield break;
        }

        switch (member)
        {
            case Type type:
                yield return type;
                break;
            case MethodBase called:
                if (called.DeclaringType is { } declaring)
                {
                    yield return declaring;
                }

                // What the call hands back and takes: reading a property of another type's record uses the property's type.
                if (called is MethodInfo { ReturnType: var returned })
                {
                    yield return returned;
                }

                foreach (var parameter in called.GetParameters())
                {
                    yield return parameter.ParameterType;
                }

                if (called is MethodInfo { IsGenericMethod: true } generic)
                {
                    foreach (var argument in generic.GetGenericArguments())
                    {
                        yield return argument;
                    }
                }

                break;
            case FieldInfo field:
                if (field.DeclaringType is { } holder)
                {
                    yield return holder;
                }

                yield return field.FieldType;
                break;
        }
    }

    private static int OperandSize(OpCode code, byte[] il, int at) => code.OperandType switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, at)),
        _ => 4,
    };
}
