using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using SmartCareer.Web.Data;
using SmartCareer.Web.Models;

namespace SmartCareer.Web.Services.CareerMatching;

internal sealed record RiasecMatch(
    string OccupationCode, string Title, double Correlation, InterestComparison Explanation);

/// <summary>Internal catalogue comparison. No Mini-IP display bands, filtering or assessment storage.</summary>
internal sealed class RiasecMatchingService(ApplicationDbContext dbContext)
{
    public async Task<IReadOnlyList<RiasecMatch>> MatchAsync(
        RiasecProfile input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var careers = await dbContext.Careers.AsNoTracking()
            .Where(career => career.IsActive && career.Category.IsActive)
            .Select(career => new
            {
                career.OccupationCode,
                career.Title,
                career.SourceVersion,
                Ratings = career.Interests.Select(item => new CareerInterest
                {
                    ElementId = item.ElementId, Value = item.Value, SourceVersion = item.SourceVersion
                }).ToList()
            })
            .ToListAsync(cancellationToken);

        var matches = new List<RiasecMatch>(careers.Count);
        foreach (var career in careers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (career.OccupationCode is null ||
                !Regex.IsMatch(career.OccupationCode, @"\A[0-9]{2}-[0-9]{4}\.[0-9]{2}\z") ||
                string.IsNullOrWhiteSpace(career.Title) ||
                career.SourceVersion != "31.0")
                throw new InvalidDataException($"Invalid O*NET 31.0 career metadata for '{career.OccupationCode}'.");

            RiasecProfile occupation;
            try
            {
                occupation = RiasecProfile.FromOccupation(career.Ratings);
            }
            catch (ArgumentException ex)
            {
                // Fail the entire comparison rather than quietly returning a partial catalogue.
                throw new InvalidDataException($"Invalid interest profile for '{career.OccupationCode}'.", ex);
            }
            matches.Add(new RiasecMatch(career.OccupationCode, career.Title,
                input.Correlate(occupation), input.CompareWith(occupation)));
        }

        return matches.OrderByDescending(match => match.Correlation)
            .ThenBy(match => match.Title, StringComparer.Ordinal)
            .ThenBy(match => match.OccupationCode, StringComparer.Ordinal)
            .ToArray();
    }
}
