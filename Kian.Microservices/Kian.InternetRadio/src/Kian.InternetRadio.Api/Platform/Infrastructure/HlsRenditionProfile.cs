namespace Kian.InternetRadio.Api.Platform.Infrastructure;

public sealed record HlsRenditionProfile(int Height, int Width, int VideoKbps)
{
    public int Bandwidth => checked((int)((VideoKbps + 128) * 1250L));

    public static IReadOnlyList<HlsRenditionProfile> Select(int width, int height, int maximumHeight)
    {
        if (width < 2 || height < 2 || width > 16384 || height > 16384)
            throw new InvalidDataException("Invalid video dimensions.");
        var ceiling = Math.Min(height, Math.Min(maximumHeight, 1080));
        if (ceiling < 2) throw new InvalidDataException("Invalid rendition ceiling.");
        var profiles = new[] { (Height:360, Rate:800), (Height:480, Rate:1400),
            (Height:720, Rate:2800), (Height:1080, Rate:5000) };
        var selected = profiles.Where(p => p.Height <= ceiling).ToList();
        if (selected.Count == 0) selected.Add((ceiling / 2 * 2, 500));
        return selected.Select(p => new HlsRenditionProfile(p.Height,
            Math.Max(2, (int)((long)width * p.Height / height / 2 * 2)), p.Rate)).ToArray();
    }
}
