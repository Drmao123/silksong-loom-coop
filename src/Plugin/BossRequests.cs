using System;
using System.Linq;
using BepInEx.Configuration;
using LoomCoop.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LoomCoop;
public sealed partial class Bridge
{
    private ConfigEntry<int> guestBossPolicy = null!;
    private readonly BossRequestQueue bossRequests = new();
    private int selectedBossRequest;
    private GUIStyle? requestLabelStyle, requestButtonStyle, requestTitleStyle;
    private uint statsHitSequence;
    private void PatchRequestAndStats()
    {
        guestBossPolicy=Config.Bind("Cooperation","GuestBossSelection",1,new ConfigDescription("0=客机可选，1=仅房主可选，2=房主审批",new AcceptableValueRange<int>(0,2)));
        Patch("SilksongMultiplayer.CombatStats","OnDamageDealt",nameof(AllowOwnedDamageStat));
    }
    private static bool AllowOwnedDamageStat() => !(Self.Round && Self.Authority && Self.rawDispatch && Self.damageSender!=0 && Self.damageSender!=Me);
    private void GuestSelectBoss(object boss,int tier,string? statue)
    {
        if(State!="Lobby" || mode!=Phase.Lobby || coopRun!=null)return;
        Send(new JObject { ["kind"]="boss-request",["id"]=Guid.NewGuid().ToString("N"),["boss"]=(string)Value(boss,"Id")!,["tier"]=tier,["statue"]=statue });
        status="已向房主发送 Boss 选择请求";
    }
    private void ReplyBossRequest(BossRequestQueue.Request r,string message)
    { Send(new JObject { ["kind"]="boss-request-result",["target"]=r.Player,["id"]=r.Id,["message"]=message }); }
    private bool HandleBossRequest(JObject p,ulong sender)
    {
        string kind=p.Value<string>("kind")??"";
        if(kind=="boss-request-result")
        { if(sender==sessionHost && p.Value<ulong>("target")==Me)status=p.Value<string>("message")??"请求结束";return true; }
        if(kind!="boss-request")return false;
        if(!Authority || sender==Me)return true;
        var r=new BossRequestQueue.Request{Id=p.Value<string>("id")??"",Boss=p.Value<string>("boss")??"",Tier=p.Value<int>("tier"),Player=sender,Statue=p.Value<string>("statue")??""};
        object? boss=Call("Godhome.BossCatalog","Find",r.Boss);
        if(boss==null || r.Tier<0 || r.Tier>2 || !(bool)Value(boss,"ArenaReady")! || !Guid.TryParseExact(r.Id,"N",out _))return true;
        if(r.Statue.Length>128 || r.Statue.Length>0 && (Prop("Godhome.Sanctum","ReturnGates") is not System.Collections.IDictionary gates || !gates.Contains((string)Call("Godhome.Sanctum","ReturnGateName",r.Statue)!)))return true;
        if(State!="Lobby" || mode!=Phase.Lobby || coopRun!=null){ReplyBossRequest(r,"当前无法开始新的 Boss 挑战");return true;}
        if(guestBossPolicy.Value==1){ReplyBossRequest(r,"房间设置不允许客机选择 Boss");return true;}
        if(guestBossPolicy.Value==0){StartApprovedBoss(r);return true;}
        if(!bossRequests.Add(r.Id,sender,r.Boss,r.Tier,Time.realtimeSinceStartup,r.Statue))ReplyBossRequest(r,"请求已拒绝，队列已满或你已有待处理请求");
        return true;
    }
    private void StartApprovedBoss(BossRequestQueue.Request r)
    {
        if(!Members.Contains(r.Player) || State!="Lobby" || mode!=Phase.Lobby){ReplyBossRequest(r,"大厅状态已变化，请重新选择");return;}
        var boss=Call("Godhome.BossCatalog","Find",r.Boss);
        if(boss==null)return;
        Prepare(boss,r.Tier,r.Statue.Length==0?null:r.Statue);
        ReplyBossRequest(r,mode==Phase.Lobby?status:"房主已同意，正在准备全员进入 Boss");
    }
    private void TickBossRequests()
    {
        if(!Authority)return;
        foreach(var r in bossRequests.Expire(Time.realtimeSinceStartup))ReplyBossRequest(r,"请求已取消，七秒内未收到房主回应");
        var requests=bossRequests.Items;
        if(State!="Lobby" || mode!=Phase.Lobby || guestBossPolicy.Value!=2)
        {foreach(var r in requests){bossRequests.Take(r.Id,Time.realtimeSinceStartup);ReplyBossRequest(r,"请求已取消，房间状态或设置已变化");}return;}
        if(requests.Length==0)return;
        selectedBossRequest=Math.Min(selectedBossRequest,requests.Length-1);
        var chat=Prop("SilksongMultiplayer.ChatUI","Instance");
        if(cocoonChatOpen || chat!=null && (bool)(Value(chat,"isOpen")??false))return;
        for(int i=0;i<requests.Length;i++)if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+i)))selectedBossRequest=i;
        if(!Input.GetKeyDown(KeyCode.H) && !Input.GetKeyDown(KeyCode.K))return;
        var chosen=bossRequests.Take(requests[selectedBossRequest].Id,Time.realtimeSinceStartup);
        if(chosen==null)return;
        if(Input.GetKeyDown(KeyCode.H))StartApprovedBoss(chosen);else ReplyBossRequest(chosen,"房主拒绝了你的 Boss 请求，请留在大厅");
    }
    private void DrawBossRequests()
    {
        if(!Active || !Authority)return;
        var oldMatrix=GUI.matrix;bool oldEnabled=GUI.enabled;
        float scale=Mathf.Max(0.75f,Mathf.Min(Screen.width/1280f,Screen.height/720f));
        GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));GUI.enabled=true;
        float height=Screen.height/scale;
        var label=requestLabelStyle ??= new GUIStyle(GUI.skin.label){fontSize=20,wordWrap=true};
        var button=requestButtonStyle ??= new GUIStyle(GUI.skin.button){fontSize=20};
        var title=requestTitleStyle ??= new GUIStyle(label){fontSize=22};
        try
        {
            var settings=Prop("SilksongMultiplayer.RoomSettingsMenu","Instance");
            bool settingsOpen=settings!=null && Value(settings,"canvasObject") is GameObject canvas && canvas.activeInHierarchy;
            if(settingsOpen)
            {
                GUILayout.BeginArea(new Rect(12,height-245,245,230),GUI.skin.box);
                GUILayout.Label("客机选择 Boss",title);
                GUILayout.Label("点击后立即保存",label);
                guestBossPolicy.Value=GUILayout.SelectionGrid(guestBossPolicy.Value,new[]{"客机可选","仅房主可选","房主审批"},1,button,GUILayout.Height(135));
                GUILayout.EndArea();
            }
            var requests=bossRequests.Items;if(requests.Length==0)return;
            float panelHeight=70+requests.Length*36;
            GUILayout.BeginArea(new Rect(12,Mathf.Max(12,height-panelHeight-(settingsOpen?255:18)),570,panelHeight),GUI.skin.box);
            GUILayout.Label("客机挑战请求",title);
            GUILayout.Label("1–9 选择　H 同意　K 拒绝",label);
            for(int i=0;i<requests.Length;i++)
            {
                var r=requests[i];var boss=Call("Godhome.BossCatalog","Find",r.Boss);
                string name=boss==null?r.Boss:(string)Value(boss,"DisplayName")!;
                GUILayout.Label((i==selectedBossRequest?"▶ ":"  ")+(i+1)+". "+name+" · "+new[]{"素织","重织","断丝"}[r.Tier]+" · "+Math.Max(0,Math.Ceiling(r.Expires-Time.realtimeSinceStartup))+"秒",label,GUILayout.Height(34));
            }
            GUILayout.EndArea();
        }
        finally {GUI.matrix=oldMatrix;GUI.enabled=oldEnabled;}
    }
}