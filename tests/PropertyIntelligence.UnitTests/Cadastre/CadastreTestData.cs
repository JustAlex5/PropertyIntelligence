namespace PropertyIntelligence.UnitTests.Cadastre;

internal static class CadastreTestData
{
    public static string GoldenFeatureCollectionPath()
    {
        var fromOutput = Path.Combine(AppContext.BaseDirectory, "testdata", "cadastre", "soi-wfs-38103-0-20.json");
        if (File.Exists(fromOutput))
        {
            return fromOutput;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "testdata", "cadastre", "soi-wfs-38103-0-20.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException("Recorded SOI Parcels_ITM response for 38103/0/20 is missing.");
    }

    public static string GoldenFeatureCollection() => File.ReadAllText(GoldenFeatureCollectionPath());
}
