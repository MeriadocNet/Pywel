using System.Globalization;
using CDSE.Core.Archives;
using CDSE.Core.Catalogs;

internal static class NpcCatalog
{
    // CharacterInfo's display name uses member 0x30 of the character's own key.
    // Resolve the playable names from the same table as the NPCs.
    public static Dictionary<uint, object> Read(GameFiles game, Dictionary<string, string> zh,
        Dictionary<string, string> en, Func<string, string> clean)
    {
        var names = new Dictionary<uint, object>();
        foreach (var key in ClientTables.Records(game.Tables("characterinfo")).Keys)
        {
            var label = (((ulong)key << 32) | 0x30).ToString(CultureInfo.InvariantCulture);
            var name = clean(zh.GetValueOrDefault(label, ""));
            var english = clean(en.GetValueOrDefault(label, ""));
            if (name.Length > 0 || english.Length > 0) names.Add(key, new { name, en = english });
        }
        return names;
    }
}
