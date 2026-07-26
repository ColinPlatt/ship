using System;

namespace Ship.CoreTests.Framework
{
    /// <summary>Marks a public parameterless method as a test case, discovered by reflection in
    /// Program.Main. Deliberately dependency-free (see Tools/CoreTests notes): this sandbox cannot
    /// run `dotnet restore`, so xunit/NUnit are unavailable and this is a minimal stand-in with the
    /// same [Fact]-per-method shape.</summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class FactAttribute : Attribute
    {
    }
}
