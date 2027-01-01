using System.Text.Json;

namespace SmartCareer.Web.Services.CareerMatching;

internal sealed record ActivityLink(int Item, string Relation, int Task, string Work, bool Description);
internal sealed record CareerEvidence(string Code, int Task, string Skill, string Work, ActivityLink[] Activities);

// Curated explanations only. Missing or invalid evidence must never affect ranking.
internal sealed class CareerEvidenceCatalog
{
    private sealed record Dataset(string Source, string Instrument, CareerEvidence[] Careers);
    private readonly Dictionary<string, CareerEvidence> careers = new(StringComparer.Ordinal);

    public CareerEvidenceCatalog(IWebHostEnvironment environment)
    {
        var path = Path.Combine(environment.ContentRootPath, "Data", "Catalogs", "mini-ip-career-evidence-31.0.json");
        try
        {
            var data = JsonSerializer.Deserialize<Dataset>(File.ReadAllText(path), JsonSerializerOptions.Web);
            if (data is not { Source: "O*NET 31.0", Instrument: MiniIpPilot.Version, Careers: not null }) return;
            var skills = GeneralSkillsPilot.CreateItems().Select(item => item.Key["general:".Length..]).ToHashSet();
            foreach (var row in data.Careers)
            {
                if (row == null || string.IsNullOrWhiteSpace(row.Code) || row.Task <= 0 ||
                    !skills.Contains(row.Skill) || string.IsNullOrWhiteSpace(row.Work) || row.Activities == null ||
                    row.Activities.Any(link => link == null || link.Item is < 1 or > 30 || link.Task <= 0 ||
                        link.Relation is not ("Direct" or "Related") || string.IsNullOrWhiteSpace(link.Work)) ||
                    row.Activities.Select(link => link.Item).Distinct().Count() != row.Activities.Length ||
                    !careers.TryAdd(row.Code, row))
                    throw new InvalidDataException("Invalid career evidence mapping.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            careers.Clear();
        }
    }

    internal CareerEvidence? Find(string code) => careers.GetValueOrDefault(code);
}
