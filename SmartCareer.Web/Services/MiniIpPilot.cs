using System.Text.Json;
using SmartCareer.Web.Models;

namespace SmartCareer.Web.Services;

internal static class MiniIpPilot
{
    internal const string Version = "2C-MiniIP-2016-local-v1";
    internal const string Source = "https://www.onetcenter.org/dl_files/Mini-IP.pdf";
    internal const string ScaleName = "Mini-IP 2016";
    private static readonly string[] Activities =
    [
        "Build kitchen cabinets",
        "Develop a new medicine",
        "Write books or plays",
        "Help people with personal or emotional problems",
        "Manage a department within a large company",
        "Install software across computers on a large network",
        "Repair household appliances",
        "Study ways to reduce water pollution",
        "Compose or arrange music",
        "Give career guidance to people",
        "Start your own business",
        "Operate a calculator",
        "Assemble electronic parts",
        "Conduct chemical experiments",
        "Create special effects for movies",
        "Perform rehabilitation therapy",
        "Negotiate business contracts",
        "Keep shipping and receiving records",
        "Drive a truck to deliver packages to offices and homes",
        "Examine blood samples using a microscope",
        "Paint sets for plays",
        "Do volunteer work at a non-profit organization",
        "Market a new line of clothing",
        "Inventory supplies using a hand-held computer",
        "Test the quality of parts before shipment",
        "Develop a way to better predict the weather",
        "Write scripts for movies or television shows",
        "Teach a high-school class",
        "Sell merchandise at a department store",
        "Stamp, sort, and distribute mail for an organization",
    ];

    private static readonly string[] AreaIds =
        ["1.B.1.a", "1.B.1.b", "1.B.1.c", "1.B.1.d", "1.B.1.e", "1.B.1.f"];

    // Appendix A, pp. 19–20, suggested positions. Computerized scoring, p. 13.
    private static readonly AssessmentScale Scale = new(ScaleName, "",
    [
        new("0", "Strongly Dislike"), new("1", "Dislike"), new("2", "Unsure"),
        new("3", "Like"), new("4", "Strongly Like")
    ]);

    private sealed record Snapshot(string Version, string Source, string Edition, string Scoring,
        string License, AssessmentItem[] Items);

    internal static string Definition { get; } = JsonSerializer.Serialize(new Snapshot(
        Version, Source, "March 2016 English research pilot, Appendix A suggested positions",
        "Computerized scoring p. 13. Sum five 0–4 choices per RIASEC element. Require 30 distinct answers.",
        "https://creativecommons.org/licenses/by-nd/4.0/",
        Activities.Select((activity, index) => new AssessmentItem(
            $"mini-ip:{index + 1:D2}", AreaIds[index % AreaIds.Length], activity, null, false, Scale: Scale)).ToArray()));

    internal static AssessmentItem[] Read(AssessmentInstrument instrument)
    {
        if (instrument.Version != Version || instrument.Definition != Definition)
            throw new InvalidDataException("The saved interest instrument does not match this pilot edition.");
        return JsonSerializer.Deserialize<Snapshot>(instrument.Definition)!.Items;
    }

    internal static Dictionary<string, int> VerifiedTotals(AssessmentPage page)
    {
        var attempt = page.Attempt;
        if (!attempt.IsInterest || attempt.SubmittedAt == null || attempt.SupersededAt != null ||
            attempt.InstrumentVersion != Version || attempt.Position != page.Review)
            throw new InvalidDataException("Invalid interest attempt.");
        var totals = Score(page.Items, attempt.Answers);
        if (attempt.Scores.Count != totals.Count || totals.Any(pair =>
            !attempt.Scores.Any(s => s.Dimension == pair.Key && s.Value == pair.Value)))
            throw new InvalidDataException("Saved scores do not agree with the submitted choices.");
        return totals;
    }

    internal static Dictionary<string, int> Score(AssessmentItem[] items, IEnumerable<AssessmentAnswer> answers)
    {
        var keys = items.ToDictionary(item => item.Key, StringComparer.Ordinal);
        var totals = AreaIds.ToDictionary(id => id, _ => 0);
        if (keys.Count != 30 || AreaIds.Any(id => items.Count(item => item.Dimension == id) != 5))
            throw new InvalidDataException("Expected five activities per interest area.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var answer in answers)
        {
            if (!keys.TryGetValue(answer.ItemKey, out var item) || !seen.Add(answer.ItemKey) ||
                !AssessmentPage.Options(item).Contains(answer.Response))
                throw new InvalidDataException("Invalid or duplicate interest response.");
            totals[item.Dimension] += answer.Response[0] - '0';
        }
        if (seen.Count != 30) throw new InvalidDataException("All 30 activities must be answered.");
        return totals;
    }
}
