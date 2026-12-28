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
    private ForgeUnits unitArt=null!;
    private readonly List<(SoldierState unit,long time,int facing)> fallen=new();
    private readonly List<(SoldierState unit,Vector2 foot,ForgeUnits.Form form)> visible=new();
    private readonly List<Rect> occupied=new();
    private readonly List<Rect> skillObstacles=new();

    private Vector2 AimPoint(SoldierState unit) =>
        new(X(unit.Position.X),Y(unit.Position.Y)-unitArt.For(unit).aim);

    private static int Facing(Vec2 from,Vec2 to,Side side)
    {
        if (from.Equals(to)) return side==Side.Player?0:4;
        return Mathf.RoundToInt(Mathf.Atan2(Y(to.Y)-Y(from.Y),X(to.X)-X(from.X))*4/Mathf.PI)&7;
    }

    private static int Tick(long ms) => (int)(ms*30/1000);

    internal static (ForgeUnits.Clip clip,int frame,int facing) Pose(
        ForgeUnits.Form form,SoldierState s,SoldierState? target,long time)
    {
        int facing=s.Moving ? Facing(s.PreviousPosition,s.Position,s.Side) :
            Facing(s.Position,target?.Position ?? s.Position,s.Side);
        if (s.DashTarget!=null)
            return (form.move,Tick((time-s.LastChargeMs)*2)%form.move.frames,Facing(s.Position,s.DashTarget.Position,s.Side));
        if (s.BearForm && Tick(time-s.TransformedAt)<form.transform.frames)
            return (form.transform,Tick(time-s.TransformedAt),facing);
        int attack=form.impact+Tick(time-s.LastAttackMs);
        if (attack<form.attack.frames && (!s.BearForm || s.LastAttackMs>=s.TransformedAt))
            return (form.attack,attack,Facing(s.Position,s.AttackTarget,s.Side));
        if (target!=null && !s.Has(Modifier.Stun))
        {
            double distance=Math.Sqrt(s.Position.DistanceSquared(target.Position));
            double reach=s.Definition.Reach;
            if (s.Definition.Range==RangeClass.Melee && distance>0)
            {
                double dx=(s.Position.X-target.Position.X)*PixelsPerUnit;
                double dy=(s.Position.Y-target.Position.Y)*Row;
                reach=Battlefield.MeleeReach(s)*distance/Math.Sqrt(dx*dx+dy*dy);
            }
            double speed=s.MoveRate(time)+(target.Moving ? target.MoveRate(time) : 0);
            double approach=distance<=reach ? 0 : speed>0 ? (distance-reach)/speed : double.PositiveInfinity;
            double until=Math.Max((s.NextAttackMs-time)/1000d,approach);
            int readyFrames=s.LastAttackMs<0 || s.Moving ? form.ready.frames : 0;
            if (until<(form.impact+readyFrames)/30d)
            {
                int frame=form.impact-(int)Math.Ceiling(until*30);
                facing=Facing(s.Position,target.Position,s.Side);
                if (frame>=0) return (form.attack,frame,facing);
                return (form.ready,form.ready.frames+frame,facing);
            }
        }
        var clip=s.Moving?form.move:form.idle;
        return (clip,(int)((Tick(time)+s.Id)%clip.frames),facing);
    }

    private static Rect DrawPose(ForgeUnits.Form form,ForgeUnits.Clip clip,int frame,int facing,Vector2 foot)
    {
        var sheet=form.Sheet;
        var bounds=new Rect(foot.x-clip.x,foot.y-clip.y,clip.width,clip.height);
        GUI.DrawTextureWithTexCoords(bounds,sheet,clip.UV(sheet,facing,frame));
        return bounds;
    }

    private void DrawForces()
    {
        long time=game.NowMs+(long)matchClock.RemainderMs;
        visible.Clear();
        occupied.Clear();
        foreach (var army in game.Sides.Values)
        foreach (var s in army.Soldiers.Values)
        {
            float x=MapX(s.Position.X);
            if (x < -96 || x>Width+96) continue;
            var foot=new Vector2(Mathf.Round(x),Mathf.Round(MapY(s.Position.Y)));
            var form=unitArt.DisplayForm(s,time);
            visible.Add((s,foot,form));
            unitArt.DrawShadow(form,foot);
        }
        for (int i=fallen.Count-1;i>=0;i--)
        {
            var (s,at,facing)=fallen[i];
            var form=unitArt.DisplayForm(s,at);
            long age=time-at;
            float alpha=Mathf.Clamp01(1-(age-form.death.frames*1000/30)/350f);
            if (alpha<=0) { fallen.RemoveAt(i); continue; }
            float x=MapX(s.Position.X);
            if (x < -96 || x>Width+96) continue;
            var foot=new Vector2(Mathf.Round(x),Mathf.Round(MapY(s.Position.Y)));
            GUI.color=Fade(Color.white,alpha);
            unitArt.DrawShadow(form,foot);
            skillObstacles.Add(DrawPose(form,form.death,Math.Min(Tick(age),form.death.frames-1),facing,foot));
            GUI.color=Color.white;
        }
        wolfPoses.Clear();
        DrawGroundSkills(time);
        visible.Sort((a,b)=>
        {
            int order=a.unit.Definition.Flying.CompareTo(b.unit.Definition.Flying);
            if (order==0) order=a.foot.y.CompareTo(b.foot.y);
            return order!=0 ? order : a.unit.Id.CompareTo(b.unit.Id);
        });
        foreach (var (s,foot,form) in visible)
        {
            var opponents=s.Side==Side.Player ? Enemy : Player;
            opponents.Soldiers.TryGetValue(s.LockedId,out var target);
            var (clip,frame,facing)=Pose(form,s,target,time);
            if (s.TotalShield>0)
            {
                GUI.color=Mint;
                GUI.DrawTexture(new Rect(foot.x-34,foot.y-form.height/2-34,68,68),circle);
                GUI.color=Color.white;
            }
            occupied.Add(DrawPose(form,clip,frame,facing,foot));
            DrawUnitSkills(s,foot,form,clip,frame,facing,time);
            if (s.DashTarget!=null)
            {
                int direction=s.DashTarget.Position.X>=s.Position.X?1:-1;
                fx.Draw("H3_Lance",foot+new Vector2(24*direction,-15),time-s.LastChargeMs,scaleX:direction);
            }
            if (s.Definition.Id=="O4" && s.Hits%4==3 && target!=null && clip.top==form.attack.top && frame<form.impact)
                fx.Draw("O4_Aim",AimPoint(target)-new Vector2(Scroll,0),frame*1000/30);
        }
        foreach (var shot in game.Shots)
            if (shot.Source.Definition.Id!="H7") DrawShot(shot,time);
        for (int i=twinArrows.Count-1;i>=0;i--)
        {
            var shot=twinArrows[i];
            if (time>=shot.Arrival+100) twinArrows.RemoveAt(i);
            else if (time>=shot.Fired+100) DrawShot(shot,time-100,true);
        }
        DrawEffects(time,false);
        foreach (var (s,foot,form) in visible)
        {
            var anchor=new Vector2(foot.x,foot.y-form.bar);
            DrawSoldierHud(s,anchor,time);
        }
        occupied.AddRange(skillObstacles);
        foreach (var (s,foot,form) in visible)
        {
            if (time-s.LastCastMs>=800) continue;
            var anchor=new Vector2(foot.x,foot.y-form.bar);
            if (PlaceSkillName(occupied,anchor) is not Rect tag) continue;
            occupied.Add(tag);
            Box(tag.x,tag.y,tag.width,tag.height,Ink);
            Center(tag.x,tag.y,tag.width,tag.height,s.LastSkill,14,Gold);
        }
    }

    internal static Rect? PlaceSkillName(List<Rect> occupied,Vector2 anchor)
    {
        var tag=new Rect(anchor.x-41,anchor.y-30,82,20);
        if (tag.x<4 || tag.xMax>Width-4) return null;
        for (int i=0;i<3;i++,tag.y-=26)
        {
            if (tag.y<85 || (tag.y<118 && tag.xMax>502 && tag.x<778)) break;
            var padded=new Rect(tag.x-4,tag.y-4,tag.width+8,tag.height+8);
            if (!Overlaps(occupied,padded)) return tag;
        }
        return null;
    }

    private static bool Overlaps(List<Rect> occupied,Rect rect)
    {
        foreach (var bounds in occupied)
            if (rect.Overlaps(bounds)) return true;
        return false;
    }

    internal static Rect? PlaceBar(List<Rect> occupied,Vector2 anchor,bool status)
    {
        var bar=new Rect(anchor.x-18,anchor.y,36,6);
        int extra=status?4:0;
        for (int i=0;i<3;i++,bar.y-=8)
        {
            var padded=new Rect(bar.x-2,bar.y-extra-2,bar.width+4,bar.height+extra+4);
            if (!Overlaps(occupied,padded)) return bar;
        }
        return null;
    }

    private void DrawShot(Shot shot,long time,bool twin=false)
    {
        string id=shot.Source.Definition.Id;
        var art=unitArt.For(shot.Source).shot;
        int facing=Facing(shot.Start,shot.FlowerVolley?shot.Target.Position:shot.Source.AttackTarget,shot.Source.Side);
        var start=new Vector2(MapX(shot.Start.X),MapY(shot.Start.Y))+art.offsets[facing];
        var end=AimPoint(shot.Target)-new Vector2(Scroll,0);
        if (Mathf.Max(start.x,end.x)<-48 || Mathf.Min(start.x,end.x)>Width+48) return;
        int tick=Tick(time-shot.Fired);
        float t=Mathf.Clamp01((time-shot.Fired)/(float)Math.Max(1,shot.Arrival-shot.Fired));
        float arc=shot.FlowerVolley?32:id=="O5"?Mathf.Min(38,Mathf.Abs(end.x-start.x)*.069f):id=="H4"?4:0;
        var point=Vector2.Lerp(start,end,t)-Vector2.up*(4*arc*t*(1-t));
        var direction=id is "E4" or "E7"?Vector2.right:end-start-Vector2.up*(4*arc*(1-2*t));
        if (id=="E4") fx.Draw(shot.FlowerVolley?"E_Bomb":"E_Bud",point,time-shot.Fired);
        else unitArt.DrawProjectile(art,tick,point,direction,false);
        float angle=Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg;
        long age=time-shot.Fired;
        if (twin) fx.Draw("H4_Twin",point,age%fx.Duration("H4_Twin"),angle);
        if (id=="O4" && shot.Target.Definition.Flying)
            fx.Draw("O4_Silver",point,age%fx.Duration("O4_Silver"),angle);
        if (id=="O5" && shot.Target.Health<=(shot.Target.Active("O5-A1",Modifier.Heal) ? .6 : .5))
        {
            var key=shot.Target.Health<.2?"O5_Execute":"O5_Weak";
            fx.Draw(key,point,age%fx.Duration(key),angle);
        }
    }

    private void DrawSoldierHud(SoldierState s,Vector2 anchor,long time)
    {
        bool status=s.Has(Modifier.Poison) || s.Has(Modifier.Slow) || s.Has(Modifier.Root);
        if (PlaceBar(occupied,anchor,status) is Rect bar)
        {
            unitArt.DrawHealth(s,bar);
            if (status)
            {
                Box(bar.x+1,bar.y-4,bar.width-2,3,s.Has(Modifier.Poison)?Mint:s.Has(Modifier.Root)?Gold:colors[0]);
                bar.yMin-=4;
            }
            occupied.Add(bar);
        }
        float x=anchor.x,y=anchor.y;
        if (options.ShowDamage && time-s.LastHitMs<410)
        {
            float v=y+8-(time-s.LastHitMs)*.053f;
            Center(x+10,v+1,55,25,"−"+s.LastDamage,16,Ink,true);
            Center(x+9,v,55,25,"−"+s.LastDamage,16,Text,true);
        }
    }
}
}
