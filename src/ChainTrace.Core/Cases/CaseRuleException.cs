namespace ChainTrace.Core.Cases;

/// <summary>A request that is well formed but breaks a case rule, such as adding a note to a closed case.</summary>
public sealed class CaseRuleException(string message) : InvalidOperationException(message);
