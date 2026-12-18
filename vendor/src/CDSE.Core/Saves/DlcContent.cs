namespace CDSE.Core.Saves;

// Content only the DLC adds (DlcContentBuilder). While Hidden, edits never add DLC items, knowledge, skills, challenges or
// map records to a save, since a game without the DLC was never seen holding them.
public sealed record DlcContent(HashSet<uint> Items, HashSet<uint> Knowledge, HashSet<uint> Quests, HashSet<uint> Missions, HashSet<string> Scenes, HashSet<uint> Characters)
{
    public static DlcContent Shared { get; } = Embedded.Load<DlcContent>("DlcContent.json");
    static DlcContent()
    {
        // The ocean cargo box and five back-alley traders appeared after the pinned catalog.
        Shared.Items.Add(1007081);
        Shared.Knowledge.UnionWith([1007031, 1007032, 1007033, 1007034, 1007035]);
    }
    public static bool Hidden { get; set; }
    internal static void Refuse(bool dlc) { if (Hidden && dlc) throw new InvalidOperationException("DLC content cannot be added to a game without the DLC installed."); }
}
