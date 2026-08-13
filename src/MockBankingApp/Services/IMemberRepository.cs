using MockBankingApp.Models;

namespace MockBankingApp.Services;

public interface IMemberRepository
{
    MemberRecord? GetById(string memberId);
    AccountRecord? GetAccount(string accountId);
}
