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
    private readonly List<(ForgeUnits.Clip clip,int frame,int facing,Vector2 body)> poses=new();
    private readonly Dictionary<Vector2Int,List<int>> nearUnits=new();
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
            return (form.move,WalkFrame(form,s),Facing(s.Position,s.DashTarget.Position,s.Side));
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
        if (s.Moving && !s.Definition.Flying) return (form.move,WalkFrame(form,s),facing);
        var clip=s.Moving?form.move:form.idle;
        return (clip,(int)((Tick(time)+s.Id)%clip.frames),facing);
    }

    private static int WalkFrame(ForgeUnits.Form form,SoldierState s)
    {
        int stride=s.BearForm?23:s.Definition.Id switch
        {
            "H1"=>16, "H3" or "O3"=>24, "H4" or "E1" or "O1"=>17, "H5"=>19, "H6"=>18,
            "E2" or "O4"=>13, "E3" or "O2"=>25, "E4"=>14, "E6"=>21, "O5"=>23, "O6"=>22, _=>20
        };
        double cycle=s.WalkPixels/(2*stride)+s.Id*.381966;
        return (int)((cycle-Math.Floor(cycle))*form.move.frames);
    }

    private static Vector2Int Bucket(Vector2 foot)=>Vector2Int.FloorToInt(foot/92);

    private bool Crowded(Vector2 point)
    {
        var cell=Bucket(point);
        int count=0;
        for (int y=cell.y-1;y<=cell.y+1;y++)
        for (int x=cell.x-1;x<=cell.x+1;x++)
        {
            if (!nearUnits.TryGetValue(new Vector2Int(x,y),out var indices)) continue;
            foreach (int i in indices)
                if ((visible[i].foot-point).sqrMagnitude<92*92 && ++count>=6) return true;
        }
        return false;
    }

    private void PreparePoses(long time)
    {
        poses.Clear();
        foreach (var indices in nearUnits.Values) indices.Clear();
        for (int i=0;i<visible.Count;i++)
        {
            var cell=Bucket(visible[i].foot);
            if (!nearUnits.TryGetValue(cell,out var indices)) nearUnits.Add(cell,indices=new List<int>());
            indices.Add(i);
        }
        for (int i=0;i<visible.Count;i++)
        {
            var (s,foot,form)=visible[i];
            var opponents=s.Side==Side.Player?Enemy:Player;
            opponents.Soldiers.TryGetValue(s.LockedId,out var target);
            var (clip,frame,facing)=Pose(form,s,target,time);
            bool dense=Crowded(foot);
            var body=foot;
            if (dense && form.contact!=null)
            {
                float shift=0;
                for (int j=i-1;j>=0;j--)
                {
                    var ally=visible[j];
                    if (ally.unit.Definition.Flying!=s.Definition.Flying || foot.y-ally.foot.y>=22) break;
                    if (ally.unit.Side!=s.Side || ally.form.contact==null) continue;
                    float dx=Mathf.Abs(foot.x-ally.foot.x);
                    if (dx<30) shift+=6*(1-dx/30)*(1-(foot.y-ally.foot.y)/22);
                }
                body.y+=Mathf.Min(10,shift);
            }
            if (form.contact!=null && clip.top==form.attack.top)
            {
                bool struck=frame>=form.impact;
                if (struck) opponents.Soldiers.TryGetValue(s.LastVictim,out target);
                var other=target==null?null:unitArt.For(target);
                var point=struck?s.AttackTarget:target?.Position??s.Position;
                var delta=new Vector2(MapX(point.X),MapY(point.Y))-body;
                body+=form.contact.Offset(facing,frame,delta,(other?.contact?.radius??10)*2,other?.aim??form.aim,dense);
            }
            if (s.LastAttacker is { } attacker && time-s.LastHitMs<234 && s.LastDamage>0)
            {
                bool heavy=attacker.BearForm || attacker.Definition.Id is "H3" or "O2" or "O3" or "E3";
                float t=(time-s.LastHitMs)/1000f;
                float power=Mathf.SmoothStep(0,heavy?7:4,t<.05f?t/.05f:1-(t-.05f)/(heavy?.183f:.117f));
                body.x+=Mathf.Sign(foot.x-MapX(attacker.Position.X))*power;
                body.y+=power*.4f;
            }
            body=Vector2Int.RoundToInt(body);
            poses.Add((clip,frame,facing,body));
            unitArt.DrawProjection(form,clip,frame,facing,Vector2.Lerp(foot,body,.65f),s.Definition.Flying,dense);
        }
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
        visible.Sort((a,b)=>
        {
            int order=a.unit.Definition.Flying.CompareTo(b.unit.Definition.Flying);
            if (order==0) order=a.foot.y.CompareTo(b.foot.y);
            return order!=0 ? order : a.unit.Id.CompareTo(b.unit.Id);
        });
        PreparePoses(time);
        wolfPoses.Clear();
        DrawGroundSkills(time);
        DrawSpellGround(time);
        for (int i=0;i<visible.Count;i++)
        {
            var (s,_,form)=visible[i];
            var (clip,frame,facing,foot)=poses[i];
            if (s.TotalShield>0 && !s.Active(rules.Spells[SpellKind.Barrier].Name,Modifier.Shield))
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
            if (s.Definition.Id=="O4" && s.Hits%4==3 && clip.top==form.attack.top && frame<form.impact &&
                (s.Side==Side.Player?Enemy:Player).Soldiers.TryGetValue(s.LockedId,out var target))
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
        DrawSpellEffects(time);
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
        var form=unitArt.For(shot.Source);
        var art=form.shot;
        int facing=Facing(shot.Start,shot.FlowerVolley?shot.Target.Position:shot.Source.AttackTarget,shot.Source.Side);
        var start=new Vector2(MapX(shot.Start.X),MapY(shot.Start.Y))+art.offsets[facing];
        var end=AimPoint(shot.Target)-new Vector2(Scroll,0);
        if (Mathf.Max(start.x,end.x)<-48 || Mathf.Min(start.x,end.x)>Width+48) return;
        int tick=Tick(time-shot.Fired);
        float t=Mathf.Clamp01((time-shot.Fired)/(float)Math.Max(1,shot.Arrival-shot.Fired));
        var point=form.flight!.Sample(start,end,t,out var direction);
        if (shot.FlowerVolley) point=Vector2.Lerp(start,end,t)-Vector2.up*(128*t*(1-t));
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
