using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartCareer.Web.Models;
using SmartCareer.Web.Security;
using SmartCareer.Web.Services;

namespace SmartCareer.Web.Controllers;

[Authorize(Roles = AppRoles.Student)]
[AutoValidateAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssessmentsController(AssessmentService service, UserManager<ApplicationUser> users,
    ILogger<AssessmentsController> logger) : Controller
{
    private async Task<string?> VerifiedId()
    {
        var user = await users.GetUserAsync(User);
        return user is { EmailConfirmed: true } ? user.Id : null;
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid? id)
    {
        var owner = await VerifiedId();
        if (owner == null) return View("Verify");
        if (!ModelState.IsValid) return BadRequest();
        var page = await service.LoadAsync(owner, id);
        if (page == null && id.HasValue) return NotFound();
        return View(page);
    }

    [HttpGet]
    public async Task<IActionResult> History()
    {
        var owner = await VerifiedId();
        if (owner == null) return View("Verify");
        return View(await service.HistoryAsync(owner));
    }

    [HttpPost]
    public async Task<IActionResult> Start()
    {
        var owner = await VerifiedId();
        if (owner == null) return Forbid();
        try
        {
            var page = await service.StartAsync(owner);
            return RedirectToAction(nameof(Index), new { id = page.Attempt.Id });
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            LogFailure(ex);
            TempData["AssessmentError"] = "Could not start the assessment. Please try again.";
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost]
    public async Task<IActionResult> Replace(Guid id, int revision, string operation, bool confirmed)
    {
        var owner = await VerifiedId();
        if (owner == null) return Forbid();
        if (!ModelState.IsValid || operation is not ("restart" or "retake") ||
            (operation == "restart" && !confirmed)) return BadRequest();
        if (await service.LoadAsync(owner, id) == null) return NotFound();
        try
        {
            var page = await service.ReplaceAsync(owner, id, revision, operation == "retake");
            if (page != null)
            {
                TempData["AssessmentSuccess"] = "New assessment started. Your previous assessment has been saved.";
                return RedirectToAction(nameof(Index), new { id = page.Attempt.Id });
            }
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            LogFailure(ex);
        }
        TempData["AssessmentError"] = "Could not start another assessment. Check your current assessment and try again.";
        return RedirectToAction(nameof(Index));
    }

    private void LogFailure(Exception error)
    {
        var sql = error.GetBaseException() as Microsoft.Data.SqlClient.SqlException;
        logger.LogError("Assessment persistence failed. Type: {Type}, SQL error: {Number}, state: {State}",
            error.GetType().Name, sql?.Number, sql?.State);
    }

    [HttpPost]
    public async Task<IActionResult> Move(Guid id, int revision, string command, string? response, int target)
    {
        var automatic = Request.Headers["X-Assessment-Save"] == "1";
        var owner = await VerifiedId();
        if (owner == null) return Forbid();
        var original = await service.LoadAsync(owner, id, readOnly: true);
        if (original == null) return NotFound();
        if (original.Attempt.Revision != revision)
        {
            if (automatic) return Conflict();
            ViewData["AssessmentError"] = "Your assessment changed in another tab. Check the latest saved answer before continuing.";
            return View(nameof(Index), original);
        }
        try
        {
            if (automatic && (command != "next" || original.Current == null)) return BadRequest();
            if (!ModelState.IsValid || !await service.MoveAsync(owner, id, revision, command, response, target))
            {
                if (automatic) return BadRequest();
                TempData["AssessmentError"] = "Check your selection and complete all required questions before submitting. If another tab changed this assessment, use the latest saved version.";
            }
            else if (automatic)
            {
                return Json(new { saved = true, revision = revision + 1 });
            }
        }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
        {
            LogFailure(ex);
            if (automatic)
                return ex is DbUpdateConcurrencyException ? Conflict() : StatusCode(503);
            // The untracked snapshot still reflects the last persisted position and progress.
            if (original.Current is { } item && AssessmentPage.Options(item).Contains(response))
                original.PendingResponse = response;
            ViewData["AssessmentError"] = ex is DbUpdateConcurrencyException
                ? "This assessment changed in another tab. Reload the latest saved version before continuing."
                : "Your answer was not saved. Your selection is still shown. Try again.";
            return View(nameof(Index), original);
        }
        return RedirectToAction(nameof(Index), new { id });
    }
}
