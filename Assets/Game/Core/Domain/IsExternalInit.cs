// Compiler shim, not application code.
//
// `init` accessors and positional records lower to a modreq on
// System.Runtime.CompilerServices.IsExternalInit. That type ships in .NET 5+
// but not in the netstandard2.1 profile Unity compiles against, so without this
// declaration every record and every `init` setter fails with
// CS0518: Predefined type 'System.Runtime.CompilerServices.IsExternalInit' is
// not defined or imported.
//
// Declaring it locally is the standard workaround. It must live in this exact
// namespace and be internal so it does not leak into the public API surface or
// collide if a future Unity runtime supplies its own.
//
// The guard is UNITY_5_3_OR_NEWER, not a framework check. Unity compiles each
// assembly separately, so every assembly using records needs its own copy. The
// Tools/CoreTests harness instead compiles all of Core flat into one DLL, where
// four copies would collide (CS0101) — and it targets net8.0, which supplies the
// real IsExternalInit anyway. Guarding on the Unity symbol gives each compiler
// exactly what it needs.
//
// See ADR-0003 for why the domain types use records at all, and what the exit
// path looks like if Unity's language support changes.

#if UNITY_5_3_OR_NEWER

using System.ComponentModel;

namespace System.Runtime.CompilerServices
{
    [EditorBrowsable(EditorBrowsableState.Never)]
    internal static class IsExternalInit
    {
    }
}

#endif
