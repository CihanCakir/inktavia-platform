namespace Aizen.Modules.MarineIntelligence.Abstraction.Request.Assessment;

/// <summary>mi/05 decision 2: the owner approves exactly the proposal version they saw.</summary>
public sealed record ApproveProposalRequest(int ProposalVersion);
