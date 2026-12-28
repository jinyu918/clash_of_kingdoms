#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using static ClashOfKingdoms.BattlefieldLayout;
using static ClashOfKingdoms.Demo.ForgeMap;

namespace ClashOfKingdoms.Demo
{
public sealed partial class KingdomsDemo
{
    private ForgeFx fx=null!;
    private readonly List<(string key,long at,int duration,Vector2 origin,SoldierState? follow,Vector2 offset,float facing)> effects=new();
    private readonly List<Shot> twinArrows=new();
    private readonly Dictionary<long,ForgeFx.Socket> wolfPoses=new();
    private HashSet<long> aura=new(),nextAura=new();
    private readonly HashSet<long> kings=new();
    private readonly Dictionary<long,long> shieldStarts=new(),markStarts=new();

    private void ClearEffects()
    {
        effects.Clear();
        twinArrows.Clear();
        wolfPoses.Clear();
        kings.Clear();
        shieldStarts.Clear();
        markStarts.Clear();
        aura.Clear();
        nextAura.Clear();
    }

    private static Vector2 Foot(SoldierState s)=>new(X(s.Position.X),Y(s.Position.Y));
    private static int Forward(SoldierState s)=>s.Side==Side.Player?1:-1;
    private void Play(string key,long at,Vector2 origin,SoldierState? follow=null,Vector2 offset=default,int duration=0,float facing=1)
    {
        if (key is "O3_Bleed" or "O1_Drain" or "O1_Pulse" or "O7_Leech")
            for (int i=effects.Count-1;i>=0;i--)
                if (effects[i].key==key && effects[i].follow==follow) effects.RemoveAt(i);
        effects.Add((key,at,duration==0?fx.Duration(key):duration,origin,follow,offset,facing));
    }

    private void Chain(string key,long at,SoldierState from,SoldierState to,int delay)
    {
        var start=AimPoint(from);
        for (int i=effects.Count-1;i>=0 && effects[i].at>=at;i--)
        {
            if (effects[i].key!=key || effects[i].follow!=from) continue;
            at+=delay;
            break;
        }
        Play(key,at,start,to,new Vector2(0,-unitArt.For(to).aim),key=="E7_Cut"?delay:fx.Duration(key));
    }

    private void OnShot(Shot shot)
    {
        var s=shot.Source;
        if (s.Definition.Id=="H4" && s.ArrowHits+1>=(shot.Fired<s.RapidEnd?3:4)) twinArrows.Add(shot);
        if (s.Definition.Id=="O4" && s.Hits%4==3)
            Play("O4_Aim",shot.Fired,AimPoint(shot.Target),shot.Target,new Vector2(0,-unitArt.For(shot.Target).aim),150);
        if (s.Definition.Id=="H7")
        {
            int facing=Facing(shot.Start,s.AttackTarget,s.Side);
            var start=Foot(s)+unitArt["H7"].shot.offsets[facing];
            Play(s.Hits%3==2?"H7_Chain":"H7_Shock",shot.Fired,start,shot.Target,new Vector2(0,-unitArt.For(shot.Target).aim));
        }
    }

    private void OnPassive(long at,PassiveEvent kind,SoldierState source,SoldierState target)
    {
        int dir=Forward(source);
        var foot=Foot(source);
        var chest=new Vector2(0,-unitArt.For(target).aim);
        switch (kind)
        {
            case PassiveEvent.Volley:
                string id=source.Definition.Id;
                if (id=="O3") id="O5";
                int delay=0;
                for (int i=effects.Count-1;i>=0 && effects[i].at>=at;i--)
                    if (effects[i].key==id && effects[i].follow==target) delay+=65;
                Play(id,at+delay,AimPoint(source),target,chest,180);
                break;
            case PassiveEvent.BurstStrike:
                Play("H3_Break",at,AimPoint(target),facing:dir);
                break;
            case PassiveEvent.Shield:
                shieldStarts[source.Id]=at;
                Play("H1_Shield",at,foot,source,new Vector2(10*dir,-11),333,dir);
                break;
            case PassiveEvent.Parry: Play("H1_Parry",at,foot,source,new Vector2(10*dir,-12),facing:dir); break;
            case PassiveEvent.Charge:
                Play("H3_Dust",at,foot+new Vector2(-5*dir,-1),facing:dir);
                break;
            case PassiveEvent.Burst: Play("H5_Burst",at,AimPoint(source)); break;
            case PassiveEvent.Ember: Play("H5_Ember",at,AimPoint(source),target,chest,150); break;
            case PassiveEvent.ArmorPierce: Play("H6_Chip",at,AimPoint(target),facing:dir); break;
            case PassiveEvent.Pierce: Play("E1_Pass",at,AimPoint(source),target,chest,180); break;
            case PassiveEvent.Vines: Play("E2_Field",at,foot,duration:source.Learned("E2-A",2)?6000:4000); break;
            case PassiveEvent.Petal: Play("E4_Petal",at,AimPoint(source),target,chest,320); break;
            case PassiveEvent.Bloom: Play("E4_Bloom",at,AimPoint(target),facing:source.Learned("E4-B")?-1:1); break;
            case PassiveEvent.Moon: Play("E5_Moon",at,Foot(target),target); break;
            case PassiveEvent.Ricochet: Chain("E7_Cut",at,source,target,140); break;
            case PassiveEvent.Leech:
                if (source.Definition.Id=="O1")
                {
                    Play("O1_Drain",at,AimPoint(target),source,duration:200);
                    Play("O1_Pulse",at+200,foot,source);
                }
                else if (source.Definition.Id=="O7")
                    Play("O7_Leech",at,AimPoint(target),source,new Vector2(0,-unitArt.For(source).aim),250);
                break;
            case PassiveEvent.Roar: Play("O2_Roar",at,foot); break;
            case PassiveEvent.Wound:
                Play("O3_Bleed",at,Foot(target),target,chest+new Vector2(-dir*8,0),facing:dir);
                break;
            case PassiveEvent.Bleed: Play("O3_Drop",at,AimPoint(target),offset:new Vector2(0,unitArt.For(target).height*.5f)); break;
            case PassiveEvent.Totem: Play("O6_Totem",at,foot+new Vector2(-15*dir,-22)); break;
            case PassiveEvent.Mark: markStarts[target.Id]=at; break;
        }
    }

    private void DrawGroundSkills(long time)
    {
        foreach (var zone in game.Zones)
        {
            var point=new Vector2(MapX(zone.Center.X),MapY(zone.Center.Y));
            bool ice=zone.Id is "H5-B1" or "H5-B2";
            var color=ice?Blue:zone.Id[0]=='E'?Mint:zone.Id[0]=='O'?Vermilion:Gold;
            Circle(zone.Center,zone.Radius,Fade(color,Crowded(point) ? .12f : .32f));
            if (zone.Id=="O6-A1") fx.Draw("O6_Totem",point,700);
            else if (zone.Id is "E3-A1" or "E2-A1") fx.Draw("E3_Bind",point,time);
            else if (zone.Id=="E4-A2")
            {
                long age=time-zone.End+5000;
                float radius=(float)zone.Radius;
                fx.Draw("E2_Field",point,age,alpha:.42f,scaleX:(float)PixelsPerUnit*radius/154,scaleY:Row*radius/81.5f);
                for (int i=0;i<8;i++)
                {
                    float angle=i*Mathf.PI/4;
                    var flower=point+new Vector2((float)PixelsPerUnit*Mathf.Cos(angle),Row*Mathf.Sin(angle))*(radius*.72f);
                    fx.Draw("E4_Bloom",flower,age-i*60,alpha:.68f,scaleX:.48f,scaleY:.48f);
                }
            }
            else if (zone.Id=="H7-B1") fx.Draw("H6_Spark",point+new Vector2(0,-20),time%160,scaleX:2,scaleY:2);
            else if (zone.Id is "O2-A1" or "H3-A1" or "H4-A2" or "H5-B1" or "O4-B2" or "H2-A1")
            {
                Box(point.x-3,point.y-30,6,30,Ink);
                Box(point.x-2,point.y-29,4,28,color);
                if (zone.Id is "O2-A1" or "H3-A1" or "H2-A1") Box(point.x,point.y-29,18,11,color);
            }
        }
        nextAura.Clear();
        foreach (var army in game.Sides.Values)
        foreach (var king in army.Soldiers.Values)
        {
            if (king.Definition.Id!="H2" || king.King!=null) continue;
            var center=Foot(king);
            if (kings.Add(king.Id))
            {
                Play("H2_Wave",time,center);
                Play("H2_Fanfare",time,center,king,new Vector2(0,-32));
            }
            foreach (var ally in army.Soldiers.Values)
            {
                if (ally==king || !king.Position.Within(ally.Position,Battlefield.HornRadius(king)) || !nextAura.Add(ally.Id)) continue;
                if (!aura.Contains(ally.Id)) Play("H2_Guard",time+150,Foot(ally),ally);
            }
        }
        (aura,nextAura)=(nextAura,aura);
        foreach (var (s,foot,form) in visible)
        {
            if (s.Definition.Id=="E4" && s.Active("E4-B2",Modifier.Rate) && time-s.LastCastMs<fx.Duration("E4_Bloom"))
                fx.Draw("E4_Bloom",foot+new Vector2(-16*Forward(s),-form.aim),time-s.LastCastMs,scaleX:1.35f,scaleY:1.35f);
            if (s.ShieldWall is Vec2 wall && s.Shield>0)
            {
                Circle(wall,Battlefield.WallRadius,Fade(Gold,.5f));
                fx.Draw("H1_Rim",new Vector2(MapX(wall.X),MapY(wall.Y)-12),time,scaleX:Forward(s));
            }
            if (s.Definition.Id=="H2" && s.King==null) fx.Draw("H2_Crown",foot+new Vector2(0,4),time);
            long age=time-s.TransformedAt-300;
            if (s.BearForm && age>=0 && age<fx.Duration("E6_Paws"))
                fx.Draw("E6_Paws",foot+new Vector2(9*Forward(s),0),age,scaleX:Forward(s));
        }
        DrawEffects(time,true);
    }

    private void DrawUnitSkills(SoldierState s,Vector2 foot,ForgeUnits.Form form,ForgeUnits.Clip clip,int frame,int facing,long time)
    {
        int dir=Forward(s);
        var head=foot-new Vector2(0,form.height);
        if (s.ThunderEnd>time && s.Learned("H7-A"))
            fx.Draw("H1_Rim",foot+new Vector2(dir*10,-form.aim),time,scaleX:dir);
        if (s.TauntUntil>time) fx.Draw("O2_Horns",head,time);
        if (s.BloodMarkUntil>time && markStarts.TryGetValue(s.Id,out long marked))
            fx.Draw("O7_Pact",foot+new Vector2(-9*dir,-form.aim),time-marked,alpha:time-marked<300?1:.6f);
        foreach (var status in s.Effects)
        {
            if (status.End<=time) continue;
            switch (status.Name)
            {
                case "H4-B2" or "E5-B1" or "E5-B2" or "O6-B2" when status.Kind==Modifier.Rate:
                case "E1-B1" or "O1-B1" when status.Kind==Modifier.Move:
                case "E4-B2" when status.Kind==Modifier.Rate:
                case "E6-B1" or "O2-B1" when status.Kind==Modifier.Armor:
                    fx.Draw("O6_Haste",foot+new Vector2(7*dir,-form.aim),time,alpha:.65f);
                    break;
                case "花种":
                    for (int i=0;i<status.Power;i++)
                        fx.Draw("E4_Petal",head+new Vector2(12*dir+i*8,4),time%350,scaleX:1.2f,scaleY:1.2f);
                    break;
                case "E4-A1" when status.Power>0:
                    for (int i=0;i<6;i++)
                    {
                        float angle=i*Mathf.PI/3+time*.002f;
                        fx.Draw("E4_Petal",foot+new Vector2(24*Mathf.Cos(angle),24*Mathf.Sin(angle)-form.aim),0,angle*Mathf.Rad2Deg);
                    }
                    break;
                case "破阵眩晕": fx.Draw("H3_Stun",head,time); break;
                case "藤蔓定身": fx.Draw("E2_Snare",foot,time); break;
                case "缠绕": fx.Draw("E3_Bind",foot,time); break;
                case "图腾": fx.Draw("O6_Haste",foot+new Vector2(dir*7,-form.aim),time,alpha:Crowded(foot)?.45f:1); break;
                case "嘲讽减伤": fx.Draw("O2_Armor",foot+new Vector2(0,-22),time,alpha:.75f); break;
            }
        }
        if (s.Shield>0 && shieldStarts.TryGetValue(s.Id,out long raised) && time-raised>=333)
            fx.Draw("H1_Rim",foot+new Vector2(dir*10,-11),time,scaleX:dir);
        if (s.BearForm && time-s.TransformedAt<fx.Duration("E6_Jade"))
            fx.Draw("E6_Jade",foot+new Vector2(3*dir,-12),time-s.TransformedAt,scaleX:dir);
        if (s.Definition.Id!="O1") return;
        string action=clip.top==form.attack.top?"Attack":clip.top==form.move.top?"Move":"Idle";
        var pose=fx.Pose(action,facing,frame);
        wolfPoses[s.Id]=pose;
        if (s.Health>.5) return;
        for (int i=0;i<pose.eyes.Length;i+=2)
            fx.Draw("O1_Fury",foot+new Vector2(pose.eyes[i],pose.eyes[i+1]),time);
        for (int i=0;i<pose.tips.Length;i+=3)
            fx.Draw("O1_Claw",foot+new Vector2(pose.tips[i],pose.tips[i+1]),(frame-4)*1000/30,pose.tips[i+2]);
    }

    private bool Crowded(Vector2 point)
    {
        int count=0;
        foreach (var item in visible)
            if ((item.foot-point).sqrMagnitude<92*92 && ++count>=6) return true;
        return false;
    }

    private void DrawEffects(long time,bool ground)
    {
        var scroll=new Vector2(Scroll,0);
        for (int i=effects.Count-1;i>=0;i--)
        {
            var (key,at,duration,origin,follow,offset,dir)=effects[i];
            long age=time-at;
            if (age>=duration || (key=="H1_Shield" && follow!.Shield==0))
            {
                effects.RemoveAt(i);
                continue;
            }
            if (age<0) continue;
            bool projectile=key.Length==2;
            if ((!projectile && (fx[key].ground || key=="O6_Totem"))!=ground) continue;
            var start=origin-scroll;
            var point=follow==null?start+offset:Foot(follow)+offset-scroll;
            if (Mathf.Max(start.x,point.x)<-200 || Mathf.Min(start.x,point.x)>Width+200) continue;
            if (projectile)
            {
                var shot=unitArt[key].shot;
                var direction=key is "E4" or "E7"?Vector2.right:point-start;
                unitArt.DrawProjectile(shot,Tick(age),Vector2.Lerp(start,point,age/(float)duration),direction,false);
                continue;
            }
            if (key is "H7_Shock" or "H7_Chain" or "H7_Link")
            {
                fx.Beam(key,start,point,age);
                continue;
            }
            bool lite=Crowded(point);
            if (lite && key is ("H2_Fanfare" or "H2_Wave" or "H3_Dust" or "O7_Leech" or "O1_Drain")) continue;
            if (lite && key=="H6_Chip") key="H6_Spark";
            float t=age/(float)duration;
            if (key=="E2_Field")
            {
                fx.Draw(key,point,age,alpha:.75f,scaleX:(float)(PixelsPerUnit*2*Battlefield.VineRadius/308),scaleY:(float)(Row*2*Battlefield.VineRadius/163));
                continue;
            }
            if (key is "O1_Drain" or "O1_Pulse")
            {
                if (!wolfPoses.TryGetValue(follow!.Id,out var pose)) continue;
                point+=new Vector2(pose.chest[0],pose.chest[1]);
            }
            if (key is "E1_Pass" or "E7_Cut")
            {
                var delta=point-start;
                var shot=unitArt[key=="E1_Pass"?"E1":"E7"].shot;
                unitArt.DrawProjectile(shot,Tick(age),Vector2.Lerp(start,point,t),key=="E1_Pass"?delta:Vector2.right,false);
                fx.Draw(key,start,age,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
                continue;
            }
            if (key=="E4_Petal")
            {
                point=Vector2.Lerp(start,point,t)+Vector2.up*(72*t*(1-t));
                Box(point.x-4,point.y-2,8,4,Mint);
                Box(point.x-2,point.y-4,4,8,Mint);
                fx.Draw(key,point,0,scaleX:.8f,scaleY:.8f);
                continue;
            }
            if (key=="E4_Bloom" && dir<0)
                for (int petal=0;petal<6;petal++)
                {
                    float angle=petal*Mathf.PI/3;
                    fx.Draw("E4_Petal",point+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(44*t),age,alpha:1-t);
                }
            if (key is "O1_Drain" or "O7_Leech" or "H5_Ember")
                point=Vector2.Lerp(start,point,key=="O1_Drain"?t*t:t)+Vector2.down*(24*t*(1-t));
            if (key=="O3_Drop") point=start+offset*(t*t);
            float size=lite && !fx[key].important ? .8f : 1;
            fx.Draw(key,point,age,alpha:size,scaleX:size*dir,scaleY:size);
        }
    }
}
}
