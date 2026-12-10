using System.Text;

namespace Resturanto.Business.Security;

public static class SlugHelper
{
    public static string Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "restaurant";
        }

        var lowered = value.Trim().ToLowerInvariant();
        var builder = new StringBuilder(lowered.Length);
        var lastWasDash = false;

        foreach (var character in lowered)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
                lastWasDash = false;
            }
            else if (!lastWasDash && builder.Length > 0)
            {
                builder.Append('-');
                lastWasDash = true;
            }
        }

        var slug = builder.ToString().Trim('-');
        if (slug.Length > 50)
        {
            slug = slug[..50].Trim('-');
        }

        return string.IsNullOrWhiteSpace(slug) ? "restaurant" : slug;
    }

    public static string EnsureUnique(string baseSlug, Func<string, bool> isTaken)
    {
        if (!isTaken(baseSlug))
        {
            return baseSlug;
        }

        for (var suffix = 2; suffix < 1000; suffix++)
        {
            var candidate = $"{baseSlug}-{suffix}";
            if (!isTaken(candidate))
            {
                return candidate;
            }
        }

        return $"{baseSlug}-{Guid.NewGuid():N}"[..Math.Min(baseSlug.Length + 9, 60)];
    }
}
