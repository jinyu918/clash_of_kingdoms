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
    private BattleSounds sounds=null!;
    private readonly List<(string key,long at,int duration,Vector2 origin,SoldierState? follow,Vector2 offset,float facing)> effects=new();
    private readonly List<(ForgeFx.Cue cue,long at,Vector2 start,SoldierState? follow,int dir)> casts=new();
    private readonly List<Shot> twinArrows=new();
    private readonly Dictionary<long,ForgeFx.Socket> wolfPoses=new();
    private HashSet<long> aura=new(),nextAura=new();
    private readonly HashSet<long> kings=new();
    private readonly Dictionary<long,long> shieldStarts=new(),markStarts=new();

    private void ClearEffects()
    {
        sounds.Clear();
        effects.Clear();
        casts.Clear();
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
        string sound=s.Definition.Id switch
        {
            "H4" or "E1"=>"bow", "H5"=>"fire", "H6"=>"gun", "H7"=>s.Hits%3==2?"H7":"lightning",
            "O4" or "O5"=>"spear", _=>"magic"
        };
        sounds.Play(sound,MapX(shot.Start.X));
        if (s.Definition.Id=="H4" && s.ArrowHits+1>=(shot.Fired<s.RapidEnd?3:4))
        {
            twinArrows.Add(shot);
            sounds.Play("H4",MapX(shot.Start.X));
        }
        if (s.Definition.Id=="O4" && s.Hits%4==3)
            Play("O4_Aim",shot.Fired,AimPoint(shot.Target),shot.Target,new Vector2(0,-unitArt.For(shot.Target).aim),150);
        if (s.Definition.Id=="H7")
        {
            int facing=Facing(shot.Start,s.AttackTarget,s.Side);
            var start=Foot(s)+unitArt.For(s).shot.offsets[facing];
            Play(s.Hits%3==2?"H7_Chain":"H7_Shock",shot.Fired,start,shot.Target,new Vector2(0,-unitArt.For(shot.Target).aim));
        }
    }

    private void OnSkillCast(long at,string id,SoldierState source,IReadOnlyList<SoldierState> targets,Vec2 center)
    {
        SoldierState? Resolve(string slot)
        {
            if (slot is "C" or "O") return source;
            if (slot=="P") return null;
            int index=slot[1]-'0';
            for (int i=0;i<targets.Count;i++)
            {
                var unit=targets[i];
                if (unit==source || (slot[0]=='T')!=(unit.Side!=source.Side)) continue;
                if (index--==0) return unit;
            }
            return null;
        }

        sounds.Play(id,MapX(source.Position.X));
        int dir=Forward(source);
        var route=fx.Route(id switch
        {
            "O4-A1" when targets.Count==1=>"O4-A1_single",
            "O4-B2" when source.Health>.65=>"O4-B2_high",
            "O1-A1" when source.Health>.5=>"O1-A1_plain",
            _=>id
        });
        long first=route[0].at;
        foreach (var cue in route)
        {
            var from=Resolve(cue.from);
            if (from==null && cue.from!="P") continue;
            bool moving=cue.to.Length>0;
            var follow=moving?Resolve(cue.to):from;
            if (moving && follow==null) continue;
            if (cue.key=="E_Refresh" && id=="E1-A2" && targets.Count<3) continue;
            if (cue.key=="O_Lock" && follow?.Has(Modifier.Root)!=true) continue;
            if (id is ("O5-A2" or "O7-B1") && cue.key is ("O_Grave" or "O_Return" or "O_Wink") && targets[0].Alive) continue;
            if (id=="O6-B2" && cue.key=="O_Haste" && !from!.Active(id,Modifier.Rate)) continue;
            if (id=="O3-B1" && cue.key=="O_Red" && !from!.Has(Modifier.Bleed)) continue;
            if (cue.key=="O_Shoulder" && !source.Active(id,Modifier.Taken)) continue;
            var start=from==null?new Vector2(X(center.X),Y(center.Y)):Foot(from);
            if (cue.from=="O")
            {
                var shot=unitArt.For(source).shot;
                start=shot.frames>0?start+shot.offsets[Facing(source.Position,follow!.Position,source.Side)]:AimPoint(source);
            }
            if (!moving && (cue.from=="O" || id is "E4-A2" or "H5-A2")) follow=null;
            if (id=="H5-A2" && !moving) start=new Vector2(X(center.X),Y(center.Y));
            casts.Add((cue,at+(cue.at-first)*1000/30,start,follow,dir));
        }
    }

    private void DrawCasts(long time,bool ground)
    {
        var scroll=new Vector2(Scroll,0);
        for (int i=casts.Count-1;i>=0;i--)
        {
            var (cue,at,start,follow,dir)=casts[i];
            long age=time-at;
            bool moving=cue.to.Length>0;
            if (age*30>=cue.n*1000 || !moving && follow!=null &&
                (!follow.Alive && fx[cue.key].loop || cue.key=="H_Barding" && !follow.Active("H3-A1",Modifier.Shield)))
            {
                casts.RemoveAt(i);
                continue;
            }
            if (age<0 || fx[cue.key].ground!=ground) continue;
            var offset=new Vector2(dir*cue.x,cue.y);
            var point=(follow==null?start:Foot(follow))-scroll;
            if (Mathf.Max(start.x-scroll.x,point.x)<-220 || Mathf.Min(start.x-scroll.x,point.x)>Width+220) continue;
            if (!moving)
            {
                if (cue.key=="O_Circle" && follow?.TotalShield==0) continue;
                string key=cue.key=="O_Fury" && follow?.Active("O1-A2",Modifier.Shield)==false?"O_Mist":cue.key;
                float opacity=!fx[key].important && Crowded(point)?.55f:1;
                fx.Draw(key,point+offset,age,alpha:opacity,scaleX:dir);
                continue;
            }
            start+=offset-scroll;
            point.y+=cue.dy;
            var delta=point-start;
            float angle=Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg;
            if (cue.span>0)
            {
                fx.Draw(cue.key,(start+point)*.5f,age,angle,scaleX:delta.magnitude/cue.span);
                continue;
            }
            float t=age*30f/(cue.n*1000);
            point=Vector2.Lerp(start,point,t)-Vector2.up*(4*cue.arc*t*(1-t));
            fx.Draw(cue.key,point,age,angle);
        }
    }

    private void OnPassive(long at,PassiveEvent kind,SoldierState source,SoldierState target)
    {
        int dir=Forward(source);
        var foot=Foot(source);
        var chest=new Vector2(0,-unitArt.For(target).aim);
        string? sound=kind switch
        {
            PassiveEvent.Shield when !source.Learned("H1-A")=>"H1",
            PassiveEvent.Charge=>source.Learned("H3-B")?"H3-B1":"H3",
            PassiveEvent.BurstStrike when source.Definition.Id=="H3" && source.Learned("H3-B",2)=>"H3-B2",
            PassiveEvent.Burst=>"H5", PassiveEvent.ArmorPierce=>"H6", PassiveEvent.Pierce=>"E1",
            PassiveEvent.Vines when !source.Learned("E2-A",2)=>"E2", PassiveEvent.Entangle=>"E3",
            PassiveEvent.Bloom=>source.Learned("E4-B")?"E4-B1":source.Learned("E4-A")?"E4-A1":"E4",
            PassiveEvent.Moon=>"E5", PassiveEvent.Transform=>"E6", PassiveEvent.Ricochet=>"E7",
            PassiveEvent.BloodRage=>"O1", PassiveEvent.Roar=>"O2", PassiveEvent.Wound=>"O3",
            PassiveEvent.Totem=>"O6", PassiveEvent.Mark=>"O7", _=>null
        };
        if (sound!=null) sounds.Play(sound,MapX(target.Position.X));
        switch (kind)
        {
            case PassiveEvent.Slash: OnSkillCast(at,"H1-B2",source,new[]{target},source.Position); break;
            case PassiveEvent.BloodClaw: OnSkillCast(at,"O3-A1",source,new[]{target},source.Position); break;
            case PassiveEvent.Execute: Play("O_Execute",at,AimPoint(target),facing:dir); break;
            case PassiveEvent.Sow: Play("E_Sow",at,AimPoint(source),target,chest,367); break;
            case PassiveEvent.LongArrow: OnSkillCast(at,"H4-A1",source,new[]{target},source.Position); break;
            case PassiveEvent.SprintHit: Play("O_Straight",at,AimPoint(target),facing:dir); break;
            case PassiveEvent.Splash: Play("H3_Break",at,AimPoint(target),facing:dir); break;
            case PassiveEvent.BurstStrike:
                if (source.Learned("H1-B")) OnSkillCast(at,"H1-B1",source,new[]{target},source.Position);
                else Play("H3_Break",at,AimPoint(target),facing:dir);
                break;
            case PassiveEvent.Shield:
                shieldStarts[source.Id]=at;
                if (source.Learned("H1-A")) OnSkillCast(at,"H1-A1",source,Array.Empty<SoldierState>(),source.Position);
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
            case PassiveEvent.Vines:
                if (source.Learned("E2-A",2)) OnSkillCast(at,"E2-A2",source,Array.Empty<SoldierState>(),source.Position);
                else Play("E2_Field",at,foot,duration:4000);
                break;
            case PassiveEvent.Petal:
            case PassiveEvent.Dew:
                Play(kind==PassiveEvent.Dew?"E_Dew":"E_Heal",at,AimPoint(source),target,chest,400);
                Play("E_Leaf",at+400,Foot(target),target,chest);
                break;
            case PassiveEvent.Bloom:
                Play(source.Learned("E4-B")?"E_Burst":"E_Bloom",at,AimPoint(target),facing:dir);
                break;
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
        }
        nextAura.Clear();
        foreach (var army in game.Sides.Values)
        foreach (var king in army.Soldiers.Values)
        {
            if (king.Definition.Id!="H2" || king.King!=null) continue;
            var center=Foot(king);
            if (kings.Add(king.Id))
            {
                sounds.Play("H2",center.x-Scroll);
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
            if (s.ShieldWall is Vec2 wall && s.Shield>0)
            {
                Circle(wall,Battlefield.WallRadius,Fade(Gold,.5f));
                fx.Draw("H_Steel",new Vector2(MapX(wall.X),MapY(wall.Y)-29),time);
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
                case "H4-B2" when status.Kind==Modifier.Rate:
                    fx.Draw("H_String",foot+new Vector2(12*dir,-form.aim),time,scaleX:dir);
                    break;
                case "花种":
                    fx.Draw(status.Power==1?"E_Seed1":"E_Seed2",foot+new Vector2(-15*dir,-form.aim),time);
                    break;
                case "E4-A1" when status.Power>0:
                    fx.Draw("E_PetalShield",foot+new Vector2(0,-form.aim),time);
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
        if (s.Route!=null)
        {
            if (s.Health<=.5) fx.Draw("O1_Fury",foot+new Vector2(7*dir,-form.height*.72f),time);
            return;
        }
        string action=clip.top==form.attack.top?"Attack":clip.top==form.move.top?"Move":"Idle";
        var pose=fx.Pose(action,facing,frame);
        wolfPoses[s.Id]=pose;
        if (s.Health>.5) return;
        for (int i=0;i<pose.eyes.Length;i+=2)
            fx.Draw("O1_Fury",foot+new Vector2(pose.eyes[i],pose.eyes[i+1]),time);
        for (int i=0;i<pose.tips.Length;i+=3)
            fx.Draw("O1_Claw",foot+new Vector2(pose.tips[i],pose.tips[i+1]),(frame-4)*1000/30,pose.tips[i+2]);
    }

    private void DrawEffects(long time,bool ground)
    {
        DrawCasts(time,ground);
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
            if ((fx[key].ground || key=="O6_Totem")!=ground) continue;
            var start=origin-scroll;
            var point=follow==null?start+offset:Foot(follow)+offset-scroll;
            if (Mathf.Max(start.x,point.x)<-200 || Mathf.Min(start.x,point.x)>Width+200) continue;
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
                if (wolfPoses.TryGetValue(follow!.Id,out var pose)) point+=new Vector2(pose.chest[0],pose.chest[1]);
                else point.y-=unitArt.For(follow).aim;
            }
            if (key is "E1_Pass" or "E7_Cut")
            {
                var delta=point-start;
                var shot=unitArt[key=="E1_Pass"?"E1":"E7"].shot;
                unitArt.DrawProjectile(shot,Tick(age),Vector2.Lerp(start,point,t),key=="E1_Pass"?delta:Vector2.right,false);
                fx.Draw(key,start,age,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
                continue;
            }
            if (key is "E_Heal" or "E_Dew" or "E_Sow")
                point=Vector2.Lerp(start,point,t)-Vector2.up*(96*t*(1-t));
            if (key is "O1_Drain" or "O7_Leech" or "H5_Ember")
                point=Vector2.Lerp(start,point,key=="O1_Drain"?t*t:t)+Vector2.down*(24*t*(1-t));
            if (key=="O3_Drop") point=start+offset*(t*t);
            float size=lite && !fx[key].important ? .8f : 1;
            fx.Draw(key,point,age,alpha:size,scaleX:size*dir,scaleY:size);
        }
    }
}
}
