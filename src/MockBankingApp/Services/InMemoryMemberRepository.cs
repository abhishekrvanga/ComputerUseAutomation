using MockBankingApp.Models;

namespace MockBankingApp.Services;

public sealed class InMemoryMemberRepository : IMemberRepository
{
    private readonly IReadOnlyDictionary<string, MemberRecord> _members;

    public InMemoryMemberRepository()
    {
        _members = new Dictionary<string, MemberRecord>(StringComparer.OrdinalIgnoreCase)
        {
            ["10001"] = Member("10001", "John Demo", 2104.31m, 4385.72m),
            ["10002"] = Member("10002", "Jane Sample", 572.18m, 12918.44m),
            ["20001"] = Member("20001", "Slow Response", 810.10m, 9050.25m),
            ["30001"] = Member("30001", "Dialog Example", 1780.44m, 6625.80m),
            ["40001"] = Member("40001", "Application Error", 400.01m, 4000.01m),
            ["50001"] = Member("50001", "Verification Required", 1210.65m, 7812.90m)
        };
    }

    public MemberRecord? GetById(string memberId) =>
        _members.TryGetValue(memberId, out var member) ? member : null;

    public AccountRecord? GetAccount(string accountId) =>
        _members.Values.SelectMany(x => x.Accounts)
            .FirstOrDefault(x => string.Equals(x.AccountId, accountId, StringComparison.OrdinalIgnoreCase));

    private static MemberRecord Member(string id, string name, decimal checking, decimal savings) =>
        new(id, name,
        [
            new AccountRecord($"{id}-CHK", "Checking", $"****{id[^4..]}", checking),
            new AccountRecord($"{id}-SAV", "Savings", $"****{ReverseLastFour(id)}", savings)
        ]);

    private static string ReverseLastFour(string id) => new(id[^4..].Reverse().ToArray());
}
