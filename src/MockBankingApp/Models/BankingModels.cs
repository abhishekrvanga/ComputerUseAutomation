namespace MockBankingApp.Models;

public sealed record MemberRecord(string MemberId, string Name, IReadOnlyList<AccountRecord> Accounts);
public sealed record AccountRecord(string AccountId, string Type, string MaskedNumber, decimal CurrentBalance);

public sealed class MemberSearchViewModel
{
    public string? MemberId { get; set; }
    public string? ErrorMessage { get; set; }
}
