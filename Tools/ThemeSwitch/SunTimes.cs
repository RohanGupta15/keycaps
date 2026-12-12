namespace Keycaps;

/// <summary>Sunrise and sunset in UTC. Null when the sun stays up (<see cref="PolarDay"/>) or down all day.</summary>
readonly record struct SunDay(DateTime? Rise, DateTime? Set, bool PolarDay);

/// <summary>
/// Sunrise and sunset from the sunrise equation (NOAA-style approximation, about a minute off at
/// mid latitudes), offline and with no location permission. See en.wikipedia.org/wiki/Sunrise_equation.
/// </summary>
static class SunTimes
{
    const double J2000 = 2451545.0;
    const double Deg = Math.PI / 180;

    /// <param name="latitude">Degrees, north positive.</param>
    /// <param name="longitude">Degrees, east positive.</param>
    public static SunDay For(DateOnly date, double latitude, double longitude)
    {
        // Days since J2000 at noon UTC on this date, then the mean solar noon at this longitude.
        var n = Math.Round((date.ToDateTime(new TimeOnly(12, 0)) - new DateTime(2000, 1, 1, 12, 0, 0)).TotalDays);
        var jStar = n - longitude / 360;

        var m = Mod(357.5291 + 0.98560028 * jStar, 360);                                  // mean anomaly
        var c = 1.9148 * Sin(m) + 0.02 * Sin(2 * m) + 0.0003 * Sin(3 * m);                // equation of the center
        var lambda = Mod(m + c + 180 + 102.9372, 360);                                    // ecliptic longitude
        var transit = J2000 + jStar + 0.0053 * Sin(m) - 0.0069 * Sin(2 * lambda);         // solar noon (Julian day)
        var sinDecl = Sin(lambda) * Sin(23.4397);

        // -0.833°: the sun's upper edge on the horizon, with refraction.
        var cosHour = (Sin(-0.833) - Sin(latitude) * sinDecl)
                      / (Math.Cos(latitude * Deg) * Math.Cos(Math.Asin(sinDecl)));
        if (cosHour < -1) return new SunDay(null, null, PolarDay: true);
        if (cosHour > 1) return new SunDay(null, null, PolarDay: false);

        var hourAngle = Math.Acos(cosHour) / Deg;
        return new SunDay(FromJulian(transit - hourAngle / 360), FromJulian(transit + hourAngle / 360), false);
    }

    static double Sin(double degrees) => Math.Sin(degrees * Deg);

    static double Mod(double x, double m) => ((x % m) + m) % m;

    static DateTime FromJulian(double jd) =>
        DateTime.SpecifyKind(new DateTime(2000, 1, 1, 12, 0, 0).AddDays(jd - J2000), DateTimeKind.Utc);
}
