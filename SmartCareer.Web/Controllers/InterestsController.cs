using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using SmartCareer.Web.Models;
using SmartCareer.Web.Security;
using SmartCareer.Web.Services;
using SmartCareer.Web.Services.CareerCatalog;
using SmartCareer.Web.Services.CareerMatching;

namespace SmartCareer.Web.Controllers;

[Authorize(Roles = AppRoles.Student)]
[ServiceFilter(typeof(InterestPilotGate))]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class InterestsController(AssessmentService assessments, IInterestResults results,
    ICareerCatalogQueryService catalog, UserManager<ApplicationUser> users) : Controller
{
    private string owner = null!;

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = await users.GetUserAsync(User);
        if (user is not { EmailConfirmed: true })
        {
            context.Result = Forbid();
            return;
        }
        if (!ModelState.IsValid)
        {
            context.Result = BadRequest();
            return;
        }
        owner = user.Id;
        var completed = await next();
        if (completed.Exception is InvalidDataException or DbUpdateException or System.Data.Common.DbException
            or System.Text.Json.JsonException)
        {
            completed.ExceptionHandled = true;
            completed.Result = View("Unavailable");
        }
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid? id)
    {
        if (id == null) return RedirectToAction("Index", "Assessments");
        var page = await assessments.LoadAsync(owner, id, readOnly: true, interest: true);
        if (page?.Attempt.SubmittedAt == null) return NotFound();
        return View("~/Views/Assessments/Saved.cshtml", page);
    }

    [HttpGet]
    public async Task<IActionResult> History() => View(await assessments.HistoryAsync(owner, interest: true));

    [HttpPost]
    public async Task<IActionResult> Retake(Guid id, int revision)
    {
        var page = await assessments.LoadAsync(owner, id, readOnly: true, interest: true);
        if (page?.Attempt.SubmittedAt == null || page.Attempt.Revision != revision) return NotFound();
        var journey = await assessments.JourneyAsync(owner);
        if (journey.Active) return RedirectToAction("Index", "Assessments");
        var next = await assessments.StartJourneyAsync(owner);
        return RedirectToAction("Index", "Assessments", new { id = next });
    }

    [HttpGet]
    public async Task<IActionResult> Results(Guid id, CancellationToken cancellationToken, bool baseline = false, int pageNumber = 1)
    {
        var result = await results.ResultsAsync(owner, id, cancellationToken);
        if (result == null) return NotFound();
        ViewData["Baseline"] = baseline;
        ViewData["PageNumber"] = pageNumber;
        return View(result);
    }

    [HttpGet]
    public async Task<IActionResult> Recommendations(Guid id, CancellationToken cancellationToken, int pageNumber = 1)
    {
        var result = await results.RecommendationsAsync(owner, id, cancellationToken);
        if (result == null) return NotFound();
        ViewData["PageNumber"] = pageNumber;
        return View(result);
    }

    [HttpGet]
    public async Task<IActionResult> Career(Guid id, string code, CancellationToken cancellationToken,
        bool baseline = false, int pageNumber = 1, bool integrated = false)
    {
        var result = integrated
            ? (await results.RecommendationsAsync(owner, id, cancellationToken))?.Interest
            : await results.ResultsAsync(owner, id, cancellationToken);
        if (integrated && baseline) return NotFound();
        if (result == null || !(baseline ? result.Baseline : result.Careers).Any(c => c.Code == code)) return NotFound();
        var detail = await catalog.GetDetailsAsync(code, null, null, 1, cancellationToken);
        if (detail == null) return NotFound();
        ViewData["InterestAttempt"] = id;
        ViewData["Integrated"] = integrated;
        ViewData["Baseline"] = baseline;
        ViewData["PageNumber"] = pageNumber;
        ViewData["Insights"] = await results.InsightsAsync(owner, code, cancellationToken, result.Page.Attempt.JourneyId);
        return View("~/Views/Careers/Details.cshtml", detail);
    }
}
