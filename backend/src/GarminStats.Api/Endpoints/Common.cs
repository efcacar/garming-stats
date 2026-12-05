using System.Security.Claims;
using System.ComponentModel.DataAnnotations;

namespace GarminStats.Api.Endpoints;

public static class Common
{
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id : throw new UnauthorizedAccessException();

    /// <summary>Validates a DTO with DataAnnotations; returns a 400 problem result or null if valid.</summary>
    public static IResult? Validate<T>(T dto) where T : class
    {
        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(dto, new ValidationContext(dto), results, validateAllProperties: true)) return null;
        var errors = results
            .SelectMany(r => (r.MemberNames.Any() ? r.MemberNames : [""]).Select(m => (m, r.ErrorMessage ?? "Inválido")))
            .GroupBy(x => x.m).ToDictionary(g => g.Key, g => g.Select(x => x.Item2).ToArray());
        return Results.ValidationProblem(errors);
    }
}
