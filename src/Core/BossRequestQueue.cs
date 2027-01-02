using System;
using System.Collections.Generic;
using System.Linq;
namespace LoomCoop.Core;
public sealed class BossRequestQueue
{
    public sealed class Request
    {
        public string Id = "", Boss = "", Statue = "";
        public ulong Player;
        public int Tier;
        public double Expires;
    }
    private readonly List<Request> items = new();
    public Request[] Items => items.ToArray();
    public void Clear() => items.Clear();
    public bool Add(string id, ulong player, string boss, int tier, double now, string statue = "")
    {
        if (!Guid.TryParseExact(id,"N",out _) || player == 0 || string.IsNullOrEmpty(boss) || tier < 0 || tier > 2
            || double.IsNaN(now) || double.IsInfinity(now) || items.Count >= 9 || items.Any(r => r.Id == id || r.Player == player)) return false;
        items.Add(new Request { Id=id, Player=player, Boss=boss, Tier=tier, Statue=statue, Expires=now+7 }); return true;
    }
    public Request[] Expire(double now)
    { var result=items.Where(r=>now>=r.Expires).ToArray(); foreach(var r in result) items.Remove(r);return result; }
    public Request? Take(string id, double now)
    { var r=items.FirstOrDefault(r=>r.Id==id);if(r==null)return null;items.Remove(r);return now<r.Expires?r:null; }
}
