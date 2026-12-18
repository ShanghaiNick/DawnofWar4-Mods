using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Il2CppInterop.Common;

namespace Dow4Mods.Shared;

/// <summary>
/// A check every plugin here runs before it hooks a game method.
///
/// A hook rewrites the first bytes of the method's machine code. In this game very small methods (an empty
/// method, a bare "return") are folded together: many unrelated methods share one piece of code. Hooking one
/// of those hooks all of them, and the game exits at startup. Constructors cannot be hooked at all.
/// Such methods are refused here, with the reason.
/// </summary>
internal static class SafeHook
{
    /// <summary>Null when the method can be hooked; otherwise why not, in plain words.</summary>
    public static string? WhyUnsafe(MethodBase? target)
    {
        if (target == null)
        {
            return "the game method was not found.";
        }

        if (target.IsConstructor)
        {
            return "it is a constructor, and constructor hooks do not attach in this game.";
        }

        IntPtr code;
        try
        {
            code = CodeAddress(target);
        }
        catch (Exception e)
        {
            return "its machine code could not be found (" + e.GetType().Name + ").";
        }

        if (code == IntPtr.Zero)
        {
            return "the method has no machine code of its own.";
        }

        var first = Marshal.ReadByte(code);
        var second = Marshal.ReadByte(code, 1);
        if (first == 0xC3 || first == 0xC2 || first == 0xE9 || first == 0xEB || first == 0xCC ||
            (first == 0xFF && second == 0x25) || (first == 0x48 && second == 0xFF))
        {
            return $"its code starts with a return or a jump (bytes {first:X2} {second:X2}), so it is too small or shared.";
        }

        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                                 BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (var type = target.DeclaringType; type != null && type != typeof(object); type = type.BaseType)
        {
            foreach (var other in type.GetMethods(all))
            {
                if (other == target || other.IsGenericMethod || other.IsAbstract)
                {
                    continue;
                }

                IntPtr otherCode;
                try
                {
                    otherCode = CodeAddress(other);
                }
                catch
                {
                    continue;
                }

                if (otherCode == code)
                {
                    return $"it shares its machine code with {type.Name}.{other.Name}.";
                }
            }
        }

        return null;
    }

    /// <summary>The address of the method's machine code: the first field of the game's record for it.</summary>
    private static IntPtr CodeAddress(MethodBase method)
    {
        var field = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method);
        if (field == null)
        {
            return IntPtr.Zero;
        }

        var methodInfo = (IntPtr)field.GetValue(null)!;
        return methodInfo == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(methodInfo);
    }
}
