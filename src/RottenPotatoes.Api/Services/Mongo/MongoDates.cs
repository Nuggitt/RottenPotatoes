namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// MongoDB har kun én datotype: et tidspunkt i UTC. En dato uden klokkeslæt (MySQL DATE, DateOnly
/// i DTO'erne) gemmes derfor som midnat UTC, ligesom migratoren gør.
/// </summary>
internal static class MongoDates
{
    public static DateTime? ToDateTime(DateOnly? date) => date?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    public static DateOnly? ToDateOnly(DateTime? dateTime) => dateTime is { } value ? DateOnly.FromDateTime(value) : null;
}
