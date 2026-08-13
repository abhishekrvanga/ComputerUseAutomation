using Microsoft.AspNetCore.Mvc;
using MockBankingApp.Models;
using MockBankingApp.Services;

namespace MockBankingApp.Controllers;

public sealed class MemberController(IMemberRepository repository) : Controller
{
    [HttpGet("/member/search")]
    public IActionResult Search()
    {
        if (!IsSignedIn()) return RedirectToAction("Login", "Auth");
        return View(new MemberSearchViewModel());
    }

    [HttpPost("/member/search")]
    [ValidateAntiForgeryToken]
    public IActionResult Search(MemberSearchViewModel model)
    {
        if (!IsSignedIn()) return RedirectToAction("Login", "Auth");

        if (string.IsNullOrWhiteSpace(model.MemberId))
        {
            model.ErrorMessage = "Member ID is required.";
            return View(model);
        }

        var memberId = model.MemberId.Trim();
        var member = repository.GetById(memberId);
        if (member is null)
        {
            model.ErrorMessage = $"No member was found for Member ID {memberId}.";
            return View(model);
        }

        return RedirectToAction(nameof(Details), new { id = member.MemberId });
    }

    [HttpGet("/member/details/{id}")]
    public IActionResult Details(string id)
    {
        if (!IsSignedIn()) return RedirectToAction("Login", "Auth");
        var member = repository.GetById(id);
        return member is null ? NotFound() : View(member);
    }

    [HttpGet("/member/accounts/{id}")]
    public async Task<IActionResult> Accounts(string id, bool continued = false)
    {
        if (!IsSignedIn()) return RedirectToAction("Login", "Auth");
        var member = repository.GetById(id);
        if (member is null) return NotFound();

        if (id == "20001")
        {
            await Task.Delay(TimeSpan.FromSeconds(4));
        }

        if (id == "30001" && !continued)
        {
            ViewBag.DialogRequired = true;
        }

        if (id == "40001")
        {
            return View("ApplicationError", member);
        }

        if (id == "50001" && HttpContext.Session.GetString("Verified50001") != "true")
        {
            return View("VerificationRequired", member);
        }

        return View(member);
    }

    [HttpPost("/member/verify/{id}")]
    [ValidateAntiForgeryToken]
    public IActionResult Verify(string id)
    {
        if (!IsSignedIn()) return RedirectToAction("Login", "Auth");
        if (id == "50001") HttpContext.Session.SetString("Verified50001", "true");
        return RedirectToAction(nameof(Accounts), new { id });
    }

    private bool IsSignedIn() => !string.IsNullOrWhiteSpace(HttpContext.Session.GetString("EmployeeId"));
}
