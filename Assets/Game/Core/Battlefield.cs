#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClashOfKingdoms
{
public sealed record Shot(SoldierState Source, SoldierState Target, Vec2 Start, long Fired, long Arrival, double Power, double Cover);
public sealed record FireZone(SoldierState Source, Vec2 Center, double Power, long Next, long End);

internal sealed partial class Battlefield
{
    private readonly RuleConfig rules;
    private readonly IReadOnlyDictionary<Side, SideState> sides;
    private readonly Action<Side,SoldierState> kill;
    private readonly Action<Side,SoldierState> breach;
    private readonly List<SoldierState> actors = new();
    private readonly List<Shot> shots = new();
    private readonly List<FireZone> fires = new();
    private readonly List<(SoldierState target, double amount)> healing = new();
    private long now;
    public IReadOnlyList<Shot> Shots => shots;
    public IReadOnlyList<FireZone> Fires => fires;

    public Battlefield(RuleConfig config, IReadOnlyDictionary<Side, SideState> armies,
        Action<Side,SoldierState> onKill, Action<Side,SoldierState> onBreach)
    {
        rules = config;
        sides = armies;
        kill = onKill;
        breach = onBreach;
    }

    internal static Side Enemy(Side side) => side == Side.Player ? Side.Computer : Side.Player;
    private Dictionary<long,SoldierState> Army(Side side) => sides[side].Soldiers;
    private static double Distance(SoldierState a, SoldierState b) => a.Position.DistanceSquared(b.Position);
    private static int Round(double value) => (int)Math.Floor(value + .5);
    private const double SearchRows=2, SearchDepth=2.5;
    private const double ContactPixels=40;
    private static double MeleeReach(SoldierState a) => ContactPixels+8*(a.Definition.Reach-1);
    private static double SeparationSquared(SoldierState a,SoldierState b)
    {
        double dx=(a.Position.X-b.Position.X)*BattlefieldLayout.PixelsPerUnit;
        double dy=(a.Position.Y-b.Position.Y)*BattlefieldLayout.Row;
        return dx*dx+dy*dy;
    }
    private static bool AtSpearRange(SoldierState a,SoldierState b) =>
        SeparationSquared(a,b)>ContactPixels*ContactPixels;

    private static bool InRange(SoldierState a,SoldierState b)
    {
        if (a.Definition.Range==RangeClass.Ranged)
            return Distance(a,b)<=a.Definition.Reach*a.Definition.Reach;
        double reach=MeleeReach(a);
        return SeparationSquared(a,b)<=reach*reach;
    }

    private static bool CanTrack(SoldierState a,SoldierState b) =>
        a.Definition.Range==RangeClass.Ranged ? InRange(a,b) :
        Math.Abs(a.Position.Y-b.Position.Y)<=SearchRows && Math.Abs(a.Position.X-b.Position.X)<=SearchDepth;

    private SoldierState? FindTarget(SoldierState a)
    {
        var enemies = Army(Enemy(a.Side));
        if (enemies.TryGetValue(a.LockedId, out var current) && current.Alive && CanTrack(a,current)) return current;
        SoldierState? nearest = null, candidate = null;
        double best=double.MaxValue, bestTracked=double.MaxValue;
        foreach (var b in enemies.Values)
        {
            if (!b.Alive) continue;
            double d = Distance(a,b);
            if (d < best || (d == best && b.Id < nearest!.Id)) { best = d; nearest = b; }
            if ((d<bestTracked || (d==bestTracked && b.Id<candidate!.Id)) && CanTrack(a,b))
            {
                bestTracked=d;
                candidate=b;
            }
        }
        a.LockedId=candidate?.Id ?? 0;
        return candidate ?? nearest;
    }

    public long NextStep(long start, long end)
    {
        foreach (var f in fires)
            if (f.Next>start) end=Math.Min(end,f.Next);
        foreach (var shot in shots)
            if (shot.Arrival>start) end=Math.Min(end,shot.Arrival);
        foreach (var side in sides.Values)
        foreach (var a in side.Soldiers.Values)
        {
            if (a.HoldUntilMs>start) end=Math.Min(end,a.HoldUntilMs);
            if (a.ChargeUntilMs>start) end=Math.Min(end,a.ChargeUntilMs);
            foreach (var e in a.Effects)
            {
                if (e.End>start) end=Math.Min(end,e.End);
                if (e.Kind is Modifier.Regen or Modifier.Poison && e.Next>start) end=Math.Min(end,e.Next);
            }
            double gap=BattlefieldLayout.DistanceToEnemyGate(a);
            if (gap<=0 || gap>1) continue;
            double speed=a.MoveRate(start);
            if (speed<=0) continue;
            long travel=Math.Max(1,(long)Math.Ceiling(gap*1000/speed-1e-7));
            end=Math.Min(end,start+travel);
        }
        return end;
    }

    private static readonly Vec2[] ContactSlots = { new(1,0), new(.6,.8), new(.6,-.8), new(0,1), new(0,-1) };
    private readonly Dictionary<long,int> occupied = new();

    private Vec2 Approach(SoldierState a, SoldierState target, double step)
    {
        occupied.TryGetValue(target.Id,out int mask);
        double radius=MeleeReach(a)-2;
        double best=double.MaxValue;
        int slot=0;
        Vec2 point=a.Position;
        for (int i=0;i<ContactSlots.Length;i++)
        {
            if ((mask & (1<<i))!=0) continue;
            var y=target.Position.Y+ContactSlots[i].Y*radius/BattlefieldLayout.Row;
            if (y<.20 || y>5.80) continue;
            var x=target.Position.X+(a.Side==Side.Player ? -1 : 1)*ContactSlots[i].X*radius/BattlefieldLayout.PixelsPerUnit;
            var p=new Vec2(x,y);
            var d=a.Position.DistanceSquared(p);
            if (d>=best) continue;
            best=d;
            point=p;
            slot=1<<i;
            if (i==0) break;
        }
        occupied[target.Id]=mask|slot;
        if (slot==0 || step==0 || (mask==0 && InRange(a,target))) return a.Position;
        if (best<=step*step) return point;
        var scale=step/Math.Sqrt(best);
        return new Vec2(a.Position.X+(point.X-a.Position.X)*scale,a.Position.Y+(point.Y-a.Position.Y)*scale);
    }

    private void AdvancePositions(long start,long elapsed)
    {
        occupied.Clear();
        foreach (var a in actors)
        {
            var distance=a.MoveRate(start)*elapsed/1000;
            var nearest=FindTarget(a);
            if (a.LockedId==0)
                a.Destination=new Vec2(a.Position.X+(a.Side==Side.Player ? distance : -distance),a.Position.Y);
            else if (a.Definition.Range==RangeClass.Melee)
                a.Destination=Approach(a,nearest!,distance);
            else a.Destination=a.Position;
        }
        foreach (var a in actors)
        {
            a.Moving=!a.Position.Equals(a.Destination);
            a.Position=a.Destination;
        }
    }

    public void Step(long time, long elapsed)
    {
        now = time;
        actors.Clear();
        foreach (var army in sides.Values) actors.AddRange(army.Soldiers.Values);
        AdvancePositions(time-elapsed,elapsed);
        foreach (var a in actors) Tick(a);
        for (int i = 0; i < fires.Count; i++)
        {
            var f = fires[i];
            if (now < f.Next) continue;
            foreach (var b in Nearby(Enemy(f.Source.Side), f.Center, 1.5, 4))
                Damage(f.Source, b, f.Power, .4);
            if (f.Next >= f.End) fires.RemoveAt(i--);
            else fires[i] = f with { Next = f.Next + 1000 };
        }
        for (int i = 0; i < shots.Count; i++)
        {
            var s = shots[i];
            if (s.Target.Alive && now < s.Arrival) continue;
            shots.RemoveAt(i--);
            if (s.Target.Alive) BasicHit(s.Source, s.Target, s.Power, s.Cover);
        }
        foreach (var a in actors)
        {
            if (!a.Alive) continue;
            var closest = FindTarget(a);
            var target = closest!=null && InRange(a,closest) ? closest : null;
            if (a.Tier > 0 && now >= a.NextCast) AutoCast(a, target, closest);
            if (target != null && target.Alive)
            {
                if (now < a.NextAttackMs) continue;
                var bonus = a.FirstHitPending ? rules.Cover : 1;
                a.FirstHitPending = false;
                a.LastAttackMs=now;
                if (a.Definition.Range == RangeClass.Melee) BasicHit(a, target, a.CurrentAttack, bonus);
                else shots.Add(new Shot(a, target, a.Position, now, now + (long)Math.Ceiling(Math.Sqrt(Distance(a,target))*100),
                    a.CurrentAttack, bonus));
                a.NextAttackMs = now + (long)Math.Ceiling(1000 / a.Rate);
            }
        }
        FlushHealing();
        foreach (var a in actors)
        {
            if (!a.Alive) Army(a.Side).Remove(a.Id);
            else if (BattlefieldLayout.DistanceToEnemyGate(a)<=1e-9)
            {
                breach(a.Side,a);
                a.Hp = 0;
            }
        }
    }

    private void Tick(SoldierState a)
    {
        for (int i = a.Effects.Count-1; i >= 0; i--)
        {
            var e = a.Effects[i];
            if (now >= e.Next && e.Next <= e.End)
            {
                if (e.Kind == Modifier.Poison) Damage(e.Source!, a, e.Power, 1);
                if (e.Kind == Modifier.Regen) Restore(a, e.Power);
                e.Next += 1000;
            }
            if (now >= e.End) a.Effects.RemoveAt(i);
        }
    }

    internal void Restore(SoldierState unit, double amount) => healing.Add((unit, amount));
    internal void FlushHealing()
    {
        foreach (var (target,amount) in healing)
            if (target.Alive) target.Hp = Math.Min(target.MaxHp, target.Hp + Round(amount * target.Factor(Modifier.Heal)));
        healing.Clear();
    }
    internal int Damage(SoldierState? a, SoldierState b, double power, double coefficient, int pierce = 0,
        Side caster = Side.Player)
    {
        if (!b.Alive) return 0;
        var type = a?.Definition.AttackType ?? AttackType.Magic;
        if (a?.Definition.Id == "H6") pierce += a.PassiveOr(15);
        var scale = coefficient * b.Factor(Modifier.Taken);
        if (type == AttackType.Pierce)
        {
            scale *= b.Factor(Modifier.Pierce);
            if (b.Definition.Id == "H2") scale *= 1 - b.PassiveOr(20)/100d;
        }
        if (type == AttackType.Magic) scale *= b.Factor(Modifier.Magic);
        var damage = Combat.ResolveHit(power,type,b.Definition.ArmorType,b.CurrentArmor-pierce,rules,scale).Damage;
        int lost = Math.Min(b.Hp, b.Absorb(damage));
        b.Hp -= lost;
        b.LastDamage = damage;
        b.LastHitMs = now;
        if (!b.Alive)
        {
            kill(a?.Side ?? caster,b);
            if (a?.Definition.Id == "O3") Restore(a,a.PassiveOr(35));
        }
        else if (b.Definition.Id == "E3" && !b.Recovered && b.Health <= .5)
        {
            b.Recovered = true;
            Restore(b,b.MaxHp * b.PassiveOr(12)/100d);
        }
        return lost;
    }

    internal void BasicHit(SoldierState a, SoldierState b, double power, double cover)
    {
        if (!b.Alive) return;
        a.Hits++;
        a.Streak = a.LastVictim == b.Id ? a.Streak + 1 : 1;
        a.LastVictim = b.Id;
        int bonus = a.Definition.Id switch
        {
            "H1" when a.Hits % 3 == 0 => a.PassiveOr(30),
            "H3" when a.Hits == 1 => 50,
            "H4" when a.Streak >= 3 => 20,
            "E1" when b.Health < a.PassiveOr(35)/100d => 30,
            "E2" when AtSpearRange(a,b) => 20,
            "E4" when Distance(a,b)>=16 => a.PassiveOr(20),
            "E6" when b.Definition.ArmorType == ArmorType.Heavy => a.PassiveOr(15),
            "O1" when a.Health<=.5 => a.PassiveOr(25),
            "O2" when b.Definition.Range == RangeClass.Ranged => a.PassiveOr(25),
            "O5" when b.Health<=.5 => a.PassiveOr(20),
            _ => 0
        };
        Damage(a,b,power,cover * (1 + bonus/100d));
        switch (a.Definition.Id)
        {
            case "H5": Splash(b.Position,1,2,a.PassiveOr(35)); break;
            case "H7" when a.Hits%3==0: Splash(b.Position,2,2,a.PassiveOr(50)); break;
            case "O4" when a.Hits%3==0: Splash(a.Position,1.8,3,a.PassiveOr(45)); break;
            case "E5" when a.Hits%3==0:
                foreach (var friend in Friends(a,3,1,x=>x.Hp<x.MaxHp)) Restore(friend,a.PassiveOr(40));
                break;
            case "E7" when a.Hits%2==0: b.Grant("风切",Modifier.Slow,a.PassiveOr(25),now,1500); break;
            case "O6": b.Grant("蚀咒",Modifier.Armor,-a.PassiveOr(10),now,3000); break;
            case "O7": b.Grant("毒牙",Modifier.Poison,a.PassiveOr(8),now,3000,a); break;
        }
        void Splash(Vec2 center,double radius,int count,int percent)
        {
            foreach (var other in Nearby(b.Side,center,radius,count,x=>x!=b)) Damage(a,other,power,percent/100d);
        }
    }

    private IEnumerable<SoldierState> Nearby(Side side, Vec2 center, double radius, int count,
        Func<SoldierState,bool>? filter = null, Func<SoldierState,double>? order = null)
    {
        var candidates = Army(side).Values.Where(x=>x.Alive && center.DistanceSquared(x.Position)<=radius*radius &&
            (filter == null || filter(x)));
        return candidates.OrderBy(order ?? (x=>center.DistanceSquared(x.Position))).ThenBy(x=>x.Id).Take(count);
    }
    private IEnumerable<SoldierState> Friends(SoldierState a,double radius,int count,Func<SoldierState,bool>? filter = null)
        => Nearby(a.Side,a.Position,radius,count,x=>x!=a && (filter==null || filter(x)),x=>x.Health);
}
}
