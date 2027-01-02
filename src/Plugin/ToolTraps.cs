using UnityEngine;
namespace LoomCoop;
public sealed partial class Bridge
{
    private static bool SnareEnemyOnly(Collider2D col)
    {
        if(!Self.runtimeAllowed || !Session || col==null)return true;
        // Remote avatars and their cocoons carry HealthManager for the
        // original multiplayer hit pipeline. They are not snare enemies.
        if(col.GetComponentInParent<HeroController>()!=null ||
           col.GetComponentInParent(T("SilksongMultiplayer.PlayerAvatar"))!=null)return false;
        var dummy=col.GetComponentInParent(T("SilksongMultiplayer.Dummy"));
        return dummy==null || !((bool)(Value(dummy,"hero")??false) || (bool)(Value(dummy,"cocoon")??false));
    }
}
