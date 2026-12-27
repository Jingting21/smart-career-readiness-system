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
[ServiceFilter(typeof(InterestPilotGate))]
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
        var journey = await service.JourneyAsync(owner, id);
        if (id == null) return View("Entry", journey);
        return journey.Id == null ? NotFound() : View("Journey", journey);
    }

    [HttpGet]
    public async Task<IActionResult> History()
    {
        var owner = await VerifiedId();
        if (owner == null) return View("Verify");
        return View(await service.HistoryAsync(owner));
    }

    [HttpGet]
    public async Task<IActionResult> Saved(Guid id)
    {
        var owner = await VerifiedId();
        if (owner == null) return Forbid();
        var page = await service.LoadAsync(owner, id, readOnly: true);
        if (page?.Attempt is not { SubmittedAt: not null, InstrumentVersion: AssessmentService.Version })
            return NotFound();
        return View(page);
    }

    [HttpPost]
    public async Task<IActionResult> Start()
    {
        var owner = await VerifiedId();
        if (owner == null) return Forbid();
        try
        {
            var id = await service.StartJourneyAsync(owner);
            return RedirectToAction(nameof(Index), new { id });
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidDataException)
        {
            LogFailure(ex);
            TempData["AssessmentError"] = "Could not start the assessment. Check your saved progress and try again.";
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Exit(Guid id, string mode)
    {
        var owner = await VerifiedId();
        if (owner == null) return Forbid();
        if (!ModelState.IsValid || mode is not ("exit" or "logout" or "restart")) return BadRequest();
        var journey = await service.JourneyAsync(owner, id);
        if (!journey.Active) return NotFound();
        ViewData["Mode"] = mode;
        return View(journey);
    }

    [HttpPost]
    public async Task<IActionResult> Leave(Guid id, Guid attemptId, int revision, string mode, string choice)
    {
        var owner = await VerifiedId();
        if (owner == null) return Forbid();
        if (!ModelState.IsValid || mode is not ("exit" or "logout" or "restart") ||
            choice is not ("keep" or "discard") || mode == "restart" && choice != "discard")
            return BadRequest();
        var journey = await service.JourneyAsync(owner, id);
        if (!journey.Active) return NotFound();
        if (journey.Current!.Attempt.Id != attemptId || journey.Current.Attempt.Revision != revision) return Conflict();
        if (choice == "discard")
        {
            try
            {
                var result = await service.DiscardJourneyAsync(owner, id, revision, mode == "restart", attemptId);
                if (result == null) return Conflict();
                if (mode == "restart") return RedirectToAction(nameof(Index), new { id = result });
            }
            catch (DbUpdateConcurrencyException) { return Conflict(); }
            catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
            {
                LogFailure(ex);
                TempData["AssessmentError"] = "Could not discard progress. Check your saved assessment before retrying.";
                return RedirectToAction(nameof(Index));
            }
        }
        if (mode == "logout")
        {
            await HttpContext.RequestServices.GetRequiredService<SignInManager<ApplicationUser>>().SignOutAsync();
            return RedirectToAction("Index", "Home");
        }
        return RedirectToAction("Dashboard", "Home");
    }

    private void LogFailure(Exception error)
    {
        var sql = error.GetBaseException() as Microsoft.Data.SqlClient.SqlException;
        logger.LogError("Assessment persistence failed. Type: {Type}, SQL error: {Number}, state: {State}",
            error.GetType().Name, sql?.Number, sql?.State);
    }

    [HttpPost]
    public async Task<IActionResult> Move(Guid id, int revision, string command, string? response, int target, Guid attemptId)
    {
        var automatic = Request.Headers["X-Assessment-Save"] == "1";
        var owner = await VerifiedId();
        if (owner == null) return Forbid();
        if (!ModelState.IsValid || (Request.HasFormContentType && Request.Form["response"].Count > 1))
            return BadRequest();
        var journey = await service.JourneyAsync(owner, id);
        if (!journey.Active) return NotFound();
        var original = journey.Current!;
        if (original.Attempt.Id != attemptId || original.Attempt.Revision != revision) return Conflict();
        if (automatic && (command != "next" || original.Current == null)) return BadRequest();
        try
        {
            if (!await service.MoveAsync(owner, original.Attempt.Id, revision, command, response, target,
                    interest: original.Attempt.IsInterest, unified: true))
            {
                if (automatic) return BadRequest();
                TempData["AssessmentError"] = "Check your answer and complete this section before confirming.";
            }
            else if (automatic)
                return Json(new { saved = true, revision = revision + 1 });
        }
        catch (Exception ex) when (ex is DbUpdateException or System.Data.Common.DbException)
        {
            LogFailure(ex);
            if (ex is DbUpdateConcurrencyException) return Conflict();
            if (automatic) return StatusCode(503);
            if (original.Current is { } item && AssessmentPage.Options(item).Contains(response))
                original.PendingResponse = response;
            ViewData["AssessmentError"] = "Your answer was not saved. Your selection is still shown. Try again.";
            return View("Journey", journey);
        }
        return RedirectToAction(nameof(Index), new { id });
    }
}
