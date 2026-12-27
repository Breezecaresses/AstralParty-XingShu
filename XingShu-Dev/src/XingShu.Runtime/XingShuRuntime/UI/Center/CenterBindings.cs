namespace XingShuRuntime.UI.Center;

/// <summary>What stands behind every line of the catalogue: where it is read, where it is written, and what it was delivered with.</summary>
internal static partial class CenterBindings
{
    internal static void Bind(CenterStore store)
    {
        BindWalk(store);
        BindFight(store);
        BindTeam(store);
        BindRecords(store);
        BindAuto(store);
        BindRoom(store);
        BindView(store);
        BindLook(store);
    }
}
