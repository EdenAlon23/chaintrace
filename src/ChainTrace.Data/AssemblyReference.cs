using System.Reflection;

namespace ChainTrace.Data;

/// <summary>Stable handle on this assembly for DI scanning and architecture tests.</summary>
public static class AssemblyReference
{
    public static Assembly Assembly => typeof(AssemblyReference).Assembly;
}
