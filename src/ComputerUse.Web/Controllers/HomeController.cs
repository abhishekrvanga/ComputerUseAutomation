using Microsoft.AspNetCore.Mvc;

namespace ComputerUse.Web.Controllers;

public sealed class HomeController : Controller
{
    public IActionResult Index() => View();
}
