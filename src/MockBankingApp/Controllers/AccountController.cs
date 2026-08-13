using Microsoft.AspNetCore.Mvc;
using MockBankingApp.Services;

namespace MockBankingApp.Controllers;

public sealed class AccountController(IMemberRepository repository) : Controller
{
    [HttpGet("/account/details/{accountId}")]
    public IActionResult Details(string accountId)
    {
        if (string.IsNullOrWhiteSpace(HttpContext.Session.GetString("EmployeeId")))
            return RedirectToAction("Login", "Auth");

        var account = repository.GetAccount(accountId);
        return account is null ? NotFound() : View(account);
    }
}
