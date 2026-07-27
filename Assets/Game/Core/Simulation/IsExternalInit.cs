// Compiler shim, not application code. See the canonical explanation in
// Assets/Game/Core/Domain/IsExternalInit.cs and ADR-0003.
//
// This type must be declared once per assembly. It is internal by convention
// (matching the IsExternalInit NuGet package) so it cannot collide with a
// future Unity runtime that supplies its own; the cost of that safety is one
// copy in each assembly whose types use records or `init` accessors.
// Ship.Persistence has no such types and therefore no copy.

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
