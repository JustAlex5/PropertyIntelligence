using NetTopologySuite.Geometries;
using NetTopologySuite.IO;

namespace PropertyIntelligence.Infrastructure.Spatial;

public static class GeometryWkt
{
    public const int IsraelTm = 2039;

    public static Geometry ParseMultiPolygon(string wkt, int srid)
    {
        var geometry = new WKTReader().Read(wkt);
        geometry.SRID = srid;
        return geometry switch
        {
            MultiPolygon multi => multi,
            Polygon polygon => new MultiPolygon([polygon]) { SRID = srid },
            _ => throw new InvalidOperationException("Geometry must be a polygon or multipolygon.")
        };
    }

    public static string ToWkt(Geometry geometry) => geometry.AsText();
}

public sealed class NetTopologySpatialPredicate : Application.Abstractions.ISpatialPredicate
{
    public bool Intersects(string geometryWktA, string geometryWktB, int srid)
    {
        var a = GeometryWkt.ParseMultiPolygon(geometryWktA, srid);
        var b = GeometryWkt.ParseMultiPolygon(geometryWktB, srid);
        return a.Intersects(b);
    }
}
