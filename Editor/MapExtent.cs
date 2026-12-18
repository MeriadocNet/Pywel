namespace Pywel;

// Both maps are crops of the same MainField. Keep the DLC crop aligned to
// whole fog bytes relative to Pywel, so both masks use the same bit shift.
internal readonly record struct MapExtent(bool Dlc)
{
    public int West => Dlc ? -14830 : -13550;
    public int North => Dlc ? 4940 : 4300;
    public int Width => Dlc ? 21600 : 12000;
    public int East => West + Width;
    public int South => North - Width;
    public int GroundSamples => Width / 2 + 2;
    public int GroundTiles => (GroundSamples + 255) / 256;
    // The extended northern edge includes peaks higher than 1,638 m.
    public int HeightScale => Dlc ? 10 : 20;
    public int MaskLeft => (West + 23584 + 5) / 10;
    public int MaskTop => (16416 - North + 5) / 10;
    public int MaskSide => Width / 10;
    public bool Contains(double x, double z) => x >= West && x < East && z <= North && z > South;
}
