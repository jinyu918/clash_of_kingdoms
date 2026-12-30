#nullable enable
using System;
using System.Linq;
using System.Collections.Generic;
using static ClashOfKingdoms.Modifier;

namespace ClashOfKingdoms
{
internal sealed partial class Battlefield
{
    internal event Action<long,string,SoldierState,IReadOnlyList<SoldierState>,Vec2>? SkillCast;
    private readonly List<SoldierState> affected=new();
    private Vec2 castCenter;

    private void Affect(SoldierState target)
    {
        if (SkillCast!=null && !affected.Contains(target)) affected.Add(target);
    }

    internal void AutoCast(SoldierState a,SoldierState? target,SoldierState? nearest)
    {
        if (a.Route==null || now<a.NextCast || a.Has(Stun)) return;
        for (int i=a.Tier-1;i>=0;i--)
        {
            var skill=a.Route.Tiers[i];
            if (skill.CooldownMs==0 || now<a.Ready[i]) continue;
            affected.Clear();
            castCenter=a.Position;
            if (!Cast(a,target,nearest,skill)) continue;
            SkillCast?.Invoke(now,skill.Id,a,affected,castCenter);
            a.Ready[i]=skill.Id=="O7-B1" && target?.Alive==false ? 0 : now+skill.CooldownMs;
            a.NextCast=now+1000;
            a.LastSkill=skill.Name;
            a.LastCastMs=now;
            return;
        }
    }

    private bool Cast(SoldierState a,SoldierState? t,SoldierState? nearest,EvolutionTier skill)
    {
        var enemy=Enemy(a.Side);
        double range=a.Definition.Reach, power=a.CurrentAttack;
        bool Close(double radius) => nearest!=null && a.Position.Within(nearest.Position,radius);
        void Buff(SoldierState x,Modifier kind,int value,double seconds)
        {
            Affect(x);
            x.Grant(skill.Id,kind,value,now,(int)(seconds*1000),a);
        }
        int Hit(SoldierState x,int pct)
        {
            if (!x.Alive) return 0;
            Affect(x);
            return Damage(a,x,power,pct/100d);
        }
        SoldierState[] Enemies(double radius,int count,SoldierState? center=null,Func<SoldierState,bool>? filter=null)
            => Nearby(enemy,center?.Position ?? a.Position,radius,count,filter).ToArray();
        SoldierState[] Allies(double radius,int count,Func<SoldierState,bool>? filter=null)
            => Friends(a,radius,count,filter).ToArray();
        SoldierState[] Rally(double radius,int count,Func<SoldierState,bool>? filter=null)
            => Nearby(a.Side,a.Position,radius,count,x=>x!=a && (filter==null || filter(x))).ToArray();
        void Zone(Vec2 center,double radius,int duration)
        {
            castCenter=center;
            Place(skill.Id,center,radius,duration,a);
        }
        void DoubleHit(SoldierState x,int pct) { Hit(x,pct); Hit(x,pct); }
        bool Melee(SoldierState x) => x.Definition.Range==RangeClass.Melee;
        bool Marked(SoldierState x) => x.BloodMarkUntil>now;
        SoldierState[] group;
        switch (skill.Id)
        {
            case "H1-A2":
                if (a.Health>.5) return false;
                group=Allies(4d/3,2);
                int pool=a.TotalShield/2;
                foreach (var ally in group)
                {
                    int share=Math.Min(pool/group.Length,ally.MaxHp/4);
                    if (share>0) Buff(ally,Shield,a.StripShield(share),4);
                    Buff(ally,Taken,-25,4);
                }
                Buff(a,Taken,-25,4);
                Zone(a.Position,WallRadius,4000);
                return true;
            case "H1-B3":
                if (t==null) return false;
                group=Enemies(1,5);
                Restore(a,group.Sum(x=>Hit(x,180))*.2,a);
                if (group.Length>=3) a.SlashHits=0;
                return true;
            case "H2-A1":
                if (!Close(10d/3)) return false;
                Buff(a,Shield,Round(a.MaxHp*.15),4);
                Buff(a,Mark,1,4);
                Zone(a.Position,8d/3,4000);
                foreach (var x in Allies(2,3)) Buff(x,Pierce,-30,4);
                return true;
            case "H2-B1":
            case "H2-B2":
                if (!Close(10d/3)) return false;
                return Summon(a,skill.Id=="H2-B2");
            case "H3-A1":
                if (!Close(10d/3)) return false;
                Buff(a,Shield,Round(a.MaxHp*.15),4);
                Zone(a.Position,5d/3,4000);
                return true;
            case "H4-A2":
                if (t==null) return false;
                bool far=LongShot(a,t);
                Hit(t,140);
                Buff(t,Root,1,far?2:1.5);
                if (far) Buff(t,Mark,1,2);
                Zone(t.Position,1d/6,far?2000:1500);
                return true;
            case "H4-B1":
                if (t==null) return false;
                DoubleHit(t,75);
                Buff(t,Slow,20,2);
                return true;
            case "H4-B2":
                if (t==null) return false;
                Buff(a,Rate,30,4);
                a.RapidEnd=now+4000;
                return true;
            case "H4-B3":
                group=Enemies(range,4);
                if (group.Length<2) return false;
                foreach (var x in group) Hit(x,130);
                if (a.Effect("H4-B2",Rate) is Status rapid)
                    a.RapidEnd=rapid.End+=Math.Min(3,group.Length)*1000;
                return true;
            case "H5-A1":
                if (t==null || (group=Enemies(1,3,t)).Length<2) return false;
                foreach (var x in group) { Hit(x,60); Buff(x,Magic,15,3); }
                return true;
            case "H5-A2":
                if (t==null) return false;
                castCenter=t.Position;
                Affect(t);
                int index=fires.FindIndex(f=>f.Center.Equals(t.Position));
                if (index<0) fires.Add(new FireZone(a,t.Position,power,now+1000,now+3000));
                else
                {
                    var fire=fires[index];
                    fires[index]=fire with { End=now+3000,Power=Math.Max(power,fire.Power),Source=power>=fire.Power?a:fire.Source };
                }
                return true;
            case "H5-B1":
                if (t==null) return false;
                Hit(t,100);
                Frost(a,t,false);
                return true;
            case "H5-B2":
                if (t==null || (group=Enemies(4d/3,3,t)).Length<2) return false;
                Zone(t.Position,4d/3,4000);
                foreach (var x in group) { Hit(x,60); Frost(a,x,true); }
                return true;
            case "H6-A1":
                var armored=Enemies(range,1,null,x=>x.CurrentArmor>=15).FirstOrDefault();
                if (armored==null) return false;
                Buff(armored,Armor,-15,4);
                Hit(armored,85);
                foreach (var x in Enemies(1,1,armored,x=>x!=armored)) Hit(x,85);
                return true;
            case "H6-B1":
                if (t==null) return false;
                Hit(t,160);
                foreach (var x in Enemies(4d/3,3)) { Hit(x,75); Buff(x,Slow,35,2); }
                return true;
            case "H7-A1":
            case "H7-B1":
                if (skill.Id=="H7-A1" ? t==null : !Close(2)) return false;
                a.ThunderCenter=skill.Id=="H7-B1"?Enemies(2,1)[0].Position:a.Position;
                a.ThunderEnd=now+6000;
                castCenter=a.ThunderCenter;
                Thunder(a);
                return true;
            case "E1-A1":
                if (t==null) return false;
                group=Behind(a,t,4d/3,1);
                if (group.Length==0) return false;
                Hit(t,90); Hit(group[0],90);
                Buff(a,Mark,1,4);
                return true;
            case "E1-A2":
                if (t==null) return false;
                group=Behind(a,t,2,2);
                Hit(t,120);
                foreach (var x in group) Hit(x,80);
                if (group.Length==2) a.Ready[0]=0;
                return true;
            case "E1-B1":
                if (!Close(2)) return false;
                Buff(a,Taken,-20,2); Buff(a,Move,30,2);
                return true;
            case "E1-B2":
                group=Enemies(range,3);
                if (group.Length<2) return false;
                foreach (var x in group) DoubleHit(x,a.Active("E1-B1",Move)?65:55);
                return true;
            case "E2-A1":
                var victim=Enemies(4d/3,1).FirstOrDefault();
                if (victim==null) return false;
                bool inVines=vines.Any(v=>v.Source.Side==a.Side && v.Center.Within(victim.Position,VineRadius));
                Buff(victim,Root,1,inVines?2:1.5);
                Zone(victim.Position,7d/30,inVines?2000:1500);
                return true;
            case "E2-B1":
                if (!Close(2)) return false;
                Buff(a,Shield,45,4);
                return true;
            case "E2-B2":
                if (a.Health>.6) return false;
                foreach (var x in Allies(4d/3,2).Append(a)) { Buff(x,Armor,15,4); Buff(x,Shield,30,4); }
                foreach (var x in Enemies(1,2)) Buff(x,Rate,-25,3);
                Zone(a.Position,4d/3,4000);
                return true;
            case "E3-A1":
                if (t==null || (group=Enemies(4d/3,3,null,x=>!x.Active("缠绕",Stun))).Length<2) return false;
                foreach (var x in group)
                {
                    Affect(x);
                    x.Grant("缠绕",Stun,1,now,1500,a);
                    Zone(x.Position,7d/30,1500);
                }
                a.ThornHits=0;
                a.ThornReadyAt=0;
                return true;
            case "E3-B2":
                group=Allies(2,3);
                if (a.Health>.6 && !group.Any(x=>x.Health<=.6)) return false;
                foreach (var x in group.Append(a)) { Buff(x,Magic,-35,4); Buff(x,Shield,60,4); }
                Zone(a.Position,2,4000);
                return true;
            case "E4-A2":
                group=Allies(8d/3,2,x=>x.Health<.8);
                if (group.Length<2) return false;
                Zone(group[0].Position,5d/3,5000);
                return true;
            case "E4-B2":
                if (!FlowerVolley(a,t,power)) return false;
                Buff(a,Rate,35,4);
                return true;
            case "E5-A1":
                var wounded=Allies(8d/3,1,x=>x.Health<=.65).FirstOrDefault();
                if (wounded==null) return false;
                Affect(wounded);
                Restore(wounded,60,a);
                wounded.Grant(skill.Id,Mark,5,now,int.MaxValue,a);
                Zone(wounded.Position,4d/15,700);
                return true;
            case "E5-A2":
                group=Allies(8d/3,3,x=>x.Health<1);
                if (group.Length<2) return false;
                foreach (var x in group) { Restore(x,45,a); Buff(x,Shield,25,3); }
                Zone(a.Position,8d/3,3000);
                Moon(a);
                return true;
            case "E5-B1":
                if (t==null || (group=Rally(2,2)).Length==0) return false;
                foreach (var x in group) Buff(x,Rate,20,3);
                group.FirstOrDefault(x=>x.Has(Slow)||x.Has(Root))?.Effects.RemoveAll(e=>e.Kind is Slow or Root);
                return true;
            case "E5-B2":
                if (t==null || (group=Rally(2,3)).Length==0) return false;
                foreach (var x in group) { Buff(x,Attack,20,4); Buff(x,Rate,15,4); }
                return true;
            case "E6-A1":
                if (!a.BearForm || t==null) return false;
                Hit(t,140); Buff(t,Root,1,1);
                if (!a.PawUsed)
                    foreach (var x in Enemies(2d/3,1,t,x=>x!=t)) Hit(x,140);
                a.PawUsed=true;
                return true;
            case "E6-A2":
                if (!a.BearForm || (group=Enemies(4d/3,3)).Length<2) return false;
                foreach (var x in group) { Hit(x,100); Buff(x,Rate,-20,3); }
                Buff(a,Taken,-20,3);
                Zone(a.Position,4d/3,3000);
                return true;
            case "E6-B1":
                if (t==null || (group=Allies(4d/3,2)).Length==0) return false;
                foreach (var x in group.Append(a)) Buff(x,Armor,15,4);
                Buff(group.Append(a).OrderBy(x=>x.Health).ThenBy(x=>x.Id).First(),Shield,40,4);
                return true;
            case "E7-A1":
                if (t==null || (group=Enemies(4d/3,4,t)).Length<2) return false;
                foreach (var x in group) { Hit(x,85); Buff(x,Slow,30,2); }
                Zone(t.Position,4d/3,2000);
                Buff(a,Mark,1,4);
                return true;
            case "E7-B1":
                if (t==null) return false;
                Buff(t,Armor,-15,4);
                Buff(t,Mark,1,4); Hit(t,70);
                foreach (var x in Enemies(2d/3,1,t,x=>x!=t)) { Buff(x,Mark,1,4); Hit(x,70); }
                return true;
            case "E7-B2":
                if (t==null || (group=Enemies(4d/3,4,t)).Length<2) return false;
                int pct=90+group.Count(x=>x.Sum(Armor)<0)*10;
                foreach (var x in group) Hit(x,pct);
                return true;
            case "O1-A1":
                if (t==null) return false;
                Hit(t,a.Health<=.5?150:110); Buff(t,Rate,-15,2);
                return true;
            case "O1-A2":
                if (t==null || a.Health>.5) return false;
                Buff(a,Shield,Round(a.MaxHp*.15),3); Buff(a,Rate,25,3);
                Zone(a.Position,1,3000);
                return true;
            case "O1-B1":
                if (t!=null || !Close(10d/3)) return false;
                int sprintShield=Math.Min(135,Round(a.MaxHp*.22));
                if (Army(enemy).Values.Any(x=>x.Alive && x!=nearest && a.Position.Within(x.Position,4))) sprintShield+=65;
                Buff(a,Move,50,2); Buff(a,Shield,sprintShield,4); a.SprintAttack=true;
                return true;
            case "O1-B2":
                if (t!=null || nearest==null || !Close(2) || a.Has(Root)) return false;
                a.Position=new Vec2(nearest.Position.X+(a.Side==Side.Player?-1:1),nearest.Position.Y);
                Hit(nearest,115); Buff(nearest,Slow,30,2);
                a.Pounced=true;
                return true;
            case "O1-B3":
                if (t==null) return false;
                int packShield=Army(enemy).Values.Count(x=>x.Alive && a.Position.Within(x.Position,2))>=3?300:30;
                foreach (var x in Enemies(1,3)) { Hit(x,80); if (a.Pounced) Buff(x,Root,1,1); }
                a.Pounced=false;
                Buff(a,Shield,packShield,3);
                return true;
            case "O2-A1":
                group=Enemies(2,3,null,x=>x.TauntTargetId!=a.Id || x.TauntUntil<=now);
                if (group.Length==0) return false;
                if (Army(enemy).Values.Count(x=>x.Alive && x.LockedId==a.Id)>=2) Buff(a,Taken,-25,3);
                foreach (var x in group) { Affect(x); x.TauntTargetId=a.Id; x.TauntUntil=now+2000; }
                Zone(a.Position,2,2000);
                return true;
            case "O2-B1":
                if (!Close(2)) return false;
                Buff(a,Armor,25,4);
                return true;
            case "O2-B2":
                if (t==null || (group=Rally(4d/3,3,Melee)).Length==0) return false;
                foreach (var x in group) Buff(x,Rate,25,4);
                Buff(a,Shield,45,4);
                Buff(group.OrderBy(x=>x.Health).ThenBy(x=>x.Id).First(),Shield,45,4);
                Zone(a.Position,4d/3,4000);
                return true;
            case "O3-A2":
                if (a.Health>.5 || (group=Enemies(1,3,null,x=>x.Has(Bleed))).Length==0) return false;
                foreach (var x in group) { Hit(x,70); Restore(a,25,a); Buff(x,Mark,1,4); }
                Zone(a.Position,1,4000);
                return true;
            case "O3-B1":
                if (t==null) return false;
                Buff(t,Armor,-15,4); Hit(t,t.Has(Bleed)?126:90);
                return true;
            case "O3-B2":
                if (t==null) return false;
                bool low=t.Health<=.5;
                Hit(t,170); Buff(t,Rate,-30,3);
                if (low) foreach (var x in Enemies(2d/3,2,t,x=>x!=t)) Hit(x,80);
                return true;
            case "O4-A1":
                group=Enemies(range,3,null,x=>x.Definition.Flying);
                if (group.Length==0) return false;
                foreach (var x in group)
                {
                    if (group.Length==1) { Hit(x,180); Buff(x,Slow,30,2); }
                    else { Hit(x,90); Buff(x,Root,1,1); }
                }
                return true;
            case "O4-B1":
                if (!Close(2)) return false;
                Buff(a,Magic,-30,4); Buff(a,Shield,40,4);
                return true;
            case "O4-B2":
                group=Enemies(4d/3,3);
                if (group.Length==0) return false;
                int spear=a.Health<=.65?110:85;
                foreach (var x in group) { Hit(x,spear); Buff(x,Root,1,1.5); }
                Zone(a.Position,4d/3,1500);
                return true;
            case "O5-A1":
                if (t==null) return false;
                Hit(t,100); Buff(t,Heal,-35,4);
                return true;
            case "O5-A2":
                var weakest=Nearby(enemy,a.Position,range,1,x=>x.Health<=.4,x=>x.Health).FirstOrDefault();
                if (weakest==null) return false;
                Hit(weakest,160);
                if (!weakest.Alive) a.Ready[0]=0;
                return true;
            case "O5-B1":
                if (t==null) return false;
                Hit(t,80); Buff(t,Slow,40,2);
                return true;
            case "O5-B2":
                if (t==null) return false;
                Hit(t,110);
                foreach (var x in Enemies(1,2,t,x=>x!=t)) Hit(x,60);
                return true;
            case "O6-A1":
                group=Allies(2,3,x=>x.Active("图腾",Rate));
                if (group.Length<2) return false;
                foreach (var x in group) { Buff(x,Taken,-20,3); Buff(x,Shield,35,4); }
                Zone(a.Position,2,4000);
                Totem(a);
                return true;
            case "O6-B1":
                if (t==null || (group=Rally(2,3,Melee)).Length==0) return false;
                foreach (var x in group) { Buff(x,Rate,20,3); Buff(x,Outgoing,10,3); }
                Zone(a.Position,2,3000);
                return true;
            case "O6-B2":
                group=Allies(2,2,x=>x.Health<=.6);
                if (group.Length==0) return false;
                foreach (var x in group)
                {
                    Restore(x,45,a); Buff(x,Attack,15,3);
                    if (x.Active("O6-B1",Rate)) Buff(x,Rate,20,3);
                }
                return true;
            case "O7-A2":
                if (t==null || !Marked(t) || t.Health>.5) return false;
                Affect(t);
                BatHit(a,t,power,1.6,true);
                foreach (var x in Enemies(4d/3,2,t,x=>x!=t && Marked(x))) { Affect(x); BatHit(a,x,power,.85,true); }
                return true;
            case "O7-B1":
                if (t==null || !Marked(t)) return false;
                Affect(t);
                if (Army(enemy).Values.Any(x=>x.Alive && x!=t && t.Position.Within(x.Position,4d/3)))
                    Buff(a,Shield,250,4);
                bool execution=t.Health<=.3;
                if (execution) Trigger(PassiveEvent.Execute,a,t);
                BatHit(a,t,power,execution?2.6:1.6,true);
                return true;
            default: throw new InvalidOperationException(skill.Id);
        }
    }
}
}
