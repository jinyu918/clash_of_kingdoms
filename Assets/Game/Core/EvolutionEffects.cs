#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using static ClashOfKingdoms.Modifier;

namespace ClashOfKingdoms
{
internal sealed record SkillZone(string Id,Vec2 Center,double Radius,long End,SoldierState Source)
{
    internal long NextHeal;
    internal int ExtraHeals;
}

internal sealed partial class Battlefield
{
    private readonly List<SkillZone> zones=new();
    internal IReadOnlyList<SkillZone> Zones=>zones;
    private long lastSoldierId;
    internal long NextSoldierId() => ++lastSoldierId;

    private void Place(string id,Vec2 center,double radius,int duration,SoldierState source)
    {
        zones.RemoveAll(z=>z.Id==id && z.Source.Side==source.Side && z.Center.Equals(center));
        zones.Add(new SkillZone(id,center,radius,now+duration,source) { NextHeal=now+1000 });
    }

    private void UpdateZones()
    {
        for (int i=zones.Count-1;i>=0;i--)
        {
            var z=zones[i];
            if (z.Id=="E4-A2" && now>=z.NextHeal && z.NextHeal<=z.End)
            {
                HealGarden(z,8,4);
                z.NextHeal+=1000;
            }
            if (z.End<=now || z.Id=="H3-A1" && (!z.Source.Alive || !z.Source.Active(z.Id,Shield)))
                zones.RemoveAt(i);
        }
    }

    private void Frost(SoldierState source,SoldierState target,bool forest)
    {
        if (!target.Alive) return;
        var frost=target.Effect("霜痕",Slow);
        if (frost!=null && (forest || frost.Power>=30))
        {
            target.Effects.Remove(frost);
            zones.RemoveAll(z=>z.Id=="H5-B1" && z.Source==target);
            target.Grant("冰裂",Root,1,now,1500,source);
            if (forest) target.Grant("冰裂",Rate,-25,now,3000,source);
            return;
        }
        target.Grant("霜痕",Slow,(frost?.Power??0)+15,now,8000,source);
        zones.RemoveAll(z=>z.Id=="H5-B1" && z.Source==target);
        Place("H5-B1",target.Position,2d/3,8000,target);
    }

    private bool Summon(SoldierState king,bool fill)
    {
        int count=Army(king.Side).Values.Count(s=>s.Alive && s.King==king);
        if (count>=2) return false;
        bool elite=king.Tier==2;
        var unit=king.Definition with
        {
            Name="亲兵",Cost=0,Passive="",Description="",Role="亲兵",
            MaxHp=Round(king.MaxHp*(elite ? .45 : .30)),Attack=Round(king.Attack*(elite ? .6 : .4)),
            Armor=Round(king.Definition.Armor*(elite ? .75 : .5)),
            AttacksPerSecond=king.Definition.AttacksPerSecond*(elite?1.25:1)
        };
        for (int i=count;i<(fill?2:count+1);i++)
        {
            var point=new Vec2(king.Position.X,Math.Clamp(king.Position.Y+(i==0?-.3:.3),.2,5.8));
            var guard=new SoldierState(NextSoldierId(),king.Side,0,unit,point,unit.MaxHp,unit.Attack)
                { King=king,Expires=now+10000 };
            Army(king.Side).Add(guard.Id,guard);
            Affect(guard);
        }
        return true;
    }

    private double Protection(SoldierState b)
    {
        int horn=0;
        bool wall=false;
        foreach (var friend in Army(b.Side).Values)
        {
            if (friend==b || !friend.Alive) continue;
            if (friend.Definition.Id=="H2" && friend.King==null && friend.Position.Within(b.Position,HornRadius(friend)))
            {
                bool elite=friend.Learned("H2-B",2) && Army(b.Side).Values.Any(x=>x.King==friend && x.Alive);
                horn=Math.Max(horn,elite?20:12);
            }
            if (friend.ShieldWall is Vec2 point && friend.Shield>0 && point.Within(b.Position,WallRadius)) wall=true;
        }
        double scale=(1-horn/100d)*(wall ? .9 : 1);
        if (b.Active("E2-B1",Shield)) scale*=.85;
        foreach (var z in zones)
            if (z.Id=="E4-A2" && z.Source.Side==b.Side && b!=z.Source && z.Center.Within(b.Position,z.Radius))
            {
                scale*=.9;
                break;
            }
        foreach (var zone in zones)
            if (zone.Id=="H3-A1" && zone.Source.Alive && zone.Source.Side==b.Side && zone.Source!=b && zone.Source.Active(zone.Id,Shield)
                && Nearby(b.Side,zone.Center,zone.Radius,2,x=>x!=zone.Source,x=>x.Health).Contains(b))
                return scale*.75;
        return scale;
    }

    private void Moon(SoldierState a)
    {
        foreach (var friend in Friends(a,8d/3,3,x=>x.Hp<x.MaxHp).ToArray())
        {
            var bonus=friend.Effect("E5-A1");
            Restore(friend,friend.MaxHp*(a.HealPercent+(bonus?.Power??0))/100d,a);
            if (bonus!=null) friend.Effects.Remove(bonus);
            Trigger(PassiveEvent.Moon,a,friend);
        }
    }

    private void Totem(SoldierState a)
    {
        Trigger(PassiveEvent.Totem,a);
        foreach (var friend in Nearby(a.Side,a.Position,2,5,x=>x!=a))
            friend.Grant("图腾",Rate,20,now,a.TotemDurationMs,a);
    }

    private void Thunder(SoldierState a)
    {
        a.ThunderHits=0;
        a.Charged=true;
        if (a.Learned("H7-A"))
        {
            a.Grant("H7-A1",Shield,Round(a.MaxHp*.2),now,(int)(a.ThunderEnd-now),a);
            return;
        }
        a.ThunderEnd=now+6000;
        Place("H7-B1",a.ThunderCenter,1,6000,a);
        double power=a.CurrentAttack;
        foreach (var x in Nearby(Enemy(a.Side),a.ThunderCenter,1,3).ToArray())
        {
            Affect(x);
            Damage(a,x,power,.6);
            if (!x.Alive) continue;
            double dx=x.Position.X-a.Position.X,dy=x.Position.Y-a.Position.Y;
            double length=Math.Sqrt(dx*dx+dy*dy);
            if (length==0) { dx=a.Side==Side.Player?1:-1; length=1; }
            var point=new Vec2(x.Position.X+.5*dx/length,Math.Clamp(x.Position.Y+.5*dy/length,.2,5.8));
            foreach (var v in vines)
                if (v.Source.Side!=x.Side && !v.Center.Within(x.Position,VineRadius) && v.Center.Within(point,VineRadius))
                    v.Entered.Add(x.Id);
            x.Position=point;
        }
    }

    private void Thorns(SoldierState a)
    {
        if (!a.Alive || a.ThornHits<a.ThornThreshold || now<a.ThornReadyAt) return;
        var enemies=Nearby(Enemy(a.Side),a.Position,4d/3,2).ToArray();
        if (enemies.Length==0) return;
        Trigger(PassiveEvent.Entangle,a);
        foreach (var x in enemies) x.Grant("缠绕",Stun,1,now,1500,a);
        if (a.Learned("E3-B"))
        {
            var rooted=Nearby(Enemy(a.Side),a.Position,4d/3,3).ToArray();
            foreach (var x in rooted) x.Grant("盘根",Root,1,now,1500,a);
            SkillCast?.Invoke(now,"E3-B1",a,rooted,a.Position);
            a.Grant("盘根",Taken,-20,now,3000,a);
        }
        a.ThornHits=0;
        a.ThornReadyAt=now+4000;
        if (a.Learned("E3-A"))
            foreach (var x in enemies) Damage(a,x,a.CurrentAttack,1.5);
    }

    private SoldierState[] Behind(SoldierState a,SoldierState b,double range,int count)
    {
        double dx=b.Position.X-a.Position.X,dy=b.Position.Y-a.Position.Y;
        double length=Math.Sqrt(dx*dx+dy*dy);
        if (length==0) { dx=a.Side==Side.Player?1:-1; length=1; }
        return Nearby(b.Side,b.Position,range,count,x=>
        {
            double u=x.Position.X-b.Position.X,v=x.Position.Y-b.Position.Y;
            return u*dx+v*dy>0 && Math.Abs(dx*v-dy*u)<length/6;
        }).ToArray();
    }

    private void BatHit(SoldierState a,SoldierState b,double power,double scale,bool marked)
    {
        int lost=Damage(a,b,power,scale);
        if (lost>0 && marked && !b.Alive && (a.Learned("O7-A",2) || a.Learned("O7-B")))
            Restore(a,a.MaxHp*.1,a);
        if (lost>0) Restore(a,lost*(marked ? a.PassiveExtra ?? 35 : a.PassiveOr(25))/100d,a,b);
    }

    private void MarkBat(SoldierState a,SoldierState b)
    {
        b.BloodMarkUntil=long.MaxValue;
        Trigger(PassiveEvent.Mark,a,b);
    }
}
}
