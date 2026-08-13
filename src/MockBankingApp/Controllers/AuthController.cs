using Microsoft.AspNetCore.Mvc;

namespace MockBankingApp.Controllers;

public sealed class AuthController : Controller
{
    [HttpGet("/login")]
    public IActionResult Login() => View();

    [HttpPost("/login")]
    [ValidateAntiForgeryToken]
    public IActionResult Login(string employeeId)
    {
        if (string.IsNullOrWhiteSpace(employeeId))
        {
            ViewBag.Error = "Employee ID is required.";
            return View();
        }

        HttpContext.Session.SetString("EmployeeId", employeeId.Trim());
        return RedirectToAction("Search", "Member");
    }

    [HttpPost("/logout")]
    [ValidateAntiForgeryToken]
    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return RedirectToAction(nameof(Login));
    }
}
