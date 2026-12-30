#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ClashOfKingdoms
{
public sealed record Shot(SoldierState Source, SoldierState Target, Vec2 Start, long Fired, long Arrival, double Power, double Cover, bool FlowerVolley=false);
public sealed record FireZone(SoldierState Source, Vec2 Center, double Power, long Next, long End);
internal sealed class VinePatch
{
    public SoldierState Source { get; }
    public Vec2 Center { get; }
    public long End { get; }
    public int Slow { get; }
    public HashSet<long> Entered { get; } = new();
    public VinePatch(SoldierState source, Vec2 center, long end, int slow) { Source=source; Center=center; End=end; Slow=slow; }
}

internal enum PassiveEvent
{
    Shield, Parry, Charge, Burst, Ember, ArmorPierce, Pierce, Vines, Petal, Dew, Bloom, Moon,
    Ricochet, Leech, Roar, Wound, Bleed, Totem, Mark, BurstStrike, Slash, BloodClaw, Execute, Sow, SprintHit, Splash, LongArrow, Transform, BloodRage, Entangle
}

internal sealed partial class Battlefield
{
    private readonly RuleConfig rules;
    private readonly IReadOnlyDictionary<Side, SideState> sides;
    private readonly Action<Side,SoldierState> kill;
    private readonly Action<Side,SoldierState> breach;
    private readonly Random random;
    private readonly List<SoldierState> actors = new();
    private readonly List<Shot> shots = new();
    private readonly List<FireZone> fires = new();
    private readonly List<VinePatch> vines = new();
    private readonly List<(SoldierState target, double amount, SoldierState? source, SoldierState? drained)> healing = new();
    private long now;
    internal event Action<Shot>? ShotFired;
    internal event Action<SoldierState,SoldierState>? BasicImpact;
    internal event Action<long,SoldierState,SoldierState>? LightningJump;
    internal event Action<long,PassiveEvent,SoldierState,SoldierState>? PassiveTriggered;
    private void Trigger(PassiveEvent kind,SoldierState unit,SoldierState? target=null) =>
        PassiveTriggered?.Invoke(now,kind,unit,target ?? unit);
    public IReadOnlyList<Shot> Shots => shots;
    public IReadOnlyList<FireZone> Fires => fires;

    public Battlefield(RuleConfig config, IReadOnlyDictionary<Side, SideState> armies,
        Action<Side,SoldierState> onKill, Action<Side,SoldierState> onBreach, Random? random = null)
    {
        rules = config;
        sides = armies;
        kill = onKill;
        breach = onBreach;
        this.random = random ?? new Random(1);
    }

    internal static Side Enemy(Side side) => side == Side.Player ? Side.Computer : Side.Player;
    private Dictionary<long,SoldierState> Army(Side side) => sides[side].Soldiers;
    private static double Distance(SoldierState a, SoldierState b) => a.Position.DistanceSquared(b.Position);
    private static int Round(double value) => (int)Math.Floor(value + .5);
    private const double SearchRows=2, SearchDepth=6;
    private const double ContactPixels=80d/3;
    internal const double VineRadius=4d/3, WallRadius=4d/3, FireRadius=1;
    internal static double HornRadius(SoldierState king) => king.Active("H2-A1") ? 8d/3 : 2;
    private static bool LongShot(SoldierState a,SoldierState b) => Distance(a,b)>=64d/9-1e-12;
    internal static double MeleeReach(SoldierState a) => ContactPixels+8*(a.Definition.Reach-2d/3);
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
            return a.Position.Within(b.Position,a.Definition.Reach);
        double reach=MeleeReach(a);
        return SeparationSquared(a,b)<=reach*reach+1e-9;
    }

    private static bool CanTrack(SoldierState a,SoldierState b) =>
        Math.Abs(a.Position.Y-b.Position.Y)<=SearchRows && Math.Abs(a.Position.X-b.Position.X)<=SearchDepth;

    private SoldierState? FindTarget(SoldierState a)
    {
        var enemies = Army(Enemy(a.Side));
        if (a.TauntTargetId != 0 && now < a.TauntUntil && enemies.TryGetValue(a.TauntTargetId, out var taunted) && taunted.Alive)
        {
            a.LockedId = taunted.Id;
            return taunted;
        }
        if (enemies.TryGetValue(a.LockedId, out var current) && current.Alive && CanTrack(a,current)) return current;
        SoldierState? nearest = null, candidate = null;
        double best=double.MaxValue, bestTracked=double.MaxValue;
        foreach (var b in enemies.Values)
        {
            if (!b.Alive) continue;
            double d = Distance(a,b);
            if (d < best || (d == best && b.Id < nearest!.Id)) { best = d; nearest = b; }
            if ((d<bestTracked || (d==bestTracked && (candidate == null || b.Id<candidate.Id))) && CanTrack(a,b))
            {
                bestTracked=d;
                candidate=b;
            }
        }
        if (candidate != null)
        {
            a.LockedId = candidate.Id;
            return candidate;
        }
        a.LockedId = nearest?.Id ?? 0;
        return nearest;
    }

    public long NextStep(long start, long end)
    {
        foreach (var zone in zones)
            if (zone.Id=="E4-A2" && zone.NextHeal>start) end=Math.Min(end,zone.NextHeal);
        foreach (var f in fires)
            if (f.Next>start) end=Math.Min(end,f.Next);
        foreach (var vine in vines)
            if (vine.End>start) end=Math.Min(end,vine.End);
        foreach (var shot in shots)
            if (shot.Arrival>start) end=Math.Min(end,shot.Arrival);
        foreach (var side in sides.Values)
        foreach (var a in side.Soldiers.Values)
        {
            if (a.Expires>start) end=Math.Min(end,a.Expires);
            if (a.HoldUntilMs>start) end=Math.Min(end,a.HoldUntilMs);
            if (a.ChargeUntilMs>start) end=Math.Min(end,a.ChargeUntilMs);
            foreach (var e in a.Effects)
            {
                if (e.End>start) end=Math.Min(end,e.End);
                if (e.Kind is Modifier.Regen or Modifier.Poison or Modifier.Bleed && e.Next>start) end=Math.Min(end,e.Next);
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
        if (step==0 || ((mask==0 || slot==0) && InRange(a,target))) return a.Position;
        if (slot==0)
        {
            double fraction=radius/Math.Sqrt(SeparationSquared(a,target));
            point=new Vec2(target.Position.X+(a.Position.X-target.Position.X)*fraction,
                target.Position.Y+(a.Position.Y-target.Position.Y)*fraction);
            best=a.Position.DistanceSquared(point);
        }
        if (best<=step*step) return point;
        var scale=step/Math.Sqrt(best);
        return new Vec2(a.Position.X+(point.X-a.Position.X)*scale,a.Position.Y+(point.Y-a.Position.Y)*scale);
    }

    private void AdvancePositions(long start,long elapsed)
    {
        occupied.Clear();
        foreach (var a in actors)
        {
            if (!a.Alive) continue;
            if (a.DashTarget is { Alive:true } victim && !a.Has(Modifier.Root) && !a.Has(Modifier.Stun))
            {
                double gap=Math.Sqrt(SeparationSquared(a,victim));
                double remaining=Math.Max(elapsed,a.LastChargeMs+SoldierState.DashDurationMs-start);
                double step=Math.Min(Math.Max(0,gap-MeleeReach(a))*elapsed/remaining,
                    a.ChargeRange*BattlefieldLayout.PixelsPerUnit*elapsed/SoldierState.DashDurationMs);
                double fraction=gap>0 ? step/gap : 0;
                a.Destination=new Vec2(a.Position.X+(victim.Position.X-a.Position.X)*fraction,
                    a.Position.Y+(victim.Position.Y-a.Position.Y)*fraction);
                continue;
            }
            a.DashTarget=null;
            var distance=a.MoveRate(start)*elapsed/1000;
            var nearest=FindTarget(a);
            if (a.LockedId==0)
                a.Destination=new Vec2(a.Position.X+(a.Side==Side.Player ? distance : -distance),a.Position.Y);
            else if (a.Definition.Range==RangeClass.Melee)
                a.Destination=Approach(a,nearest!,distance);
            else if (nearest != null && !InRange(a, nearest))
            {
                var dx = nearest.Position.X - a.Position.X;
                var dy = nearest.Position.Y - a.Position.Y;
                var length = Math.Sqrt(dx * dx + dy * dy);
                if (length <= distance || length <= double.Epsilon) a.Destination = nearest.Position;
                else a.Destination = new Vec2(a.Position.X + dx / length * distance, a.Position.Y + dy / length * distance);
            }
            else a.Destination=a.Position;
        }
        foreach (var a in actors)
        {
            if (!a.Alive) continue;
            a.PreviousPosition=a.Position;
            a.Moving=!a.Position.Equals(a.Destination);
            if (a.Moving && !a.Definition.Flying)
            {
                double dx=(a.Destination.X-a.Position.X)*BattlefieldLayout.PixelsPerUnit;
                double dy=(a.Destination.Y-a.Position.Y)*BattlefieldLayout.Row;
                a.WalkPixels+=Math.Sqrt(dx*dx+dy*dy);
            }
            a.Position=a.Destination;
        }
    }

    public void Step(long time, long elapsed)
    {
        now = time;
        actors.Clear();
        foreach (var army in sides.Values) actors.AddRange(army.Soldiers.Values);
        foreach (var a in actors)
            if (a.King!=null && a.Expires<=now) a.Hp=0;
        AdvancePositions(time-elapsed,elapsed);
        foreach (var a in actors) if (a.Alive) Tick(a);
        UpdateZones();
        for (int i = 0; i < fires.Count; i++)
        {
            var f = fires[i];
            if (now < f.Next) continue;
            foreach (var b in Nearby(Enemy(f.Source.Side), f.Center, FireRadius, 4))
                Damage(f.Source, b, f.Power, .4);
            if (f.Next >= f.End) fires.RemoveAt(i--);
            else fires[i] = f with { Next = f.Next + 1000 };
        }
        for (int i = vines.Count - 1; i >= 0; i--)
        {
            var vine = vines[i];
            if (now >= vine.End) { vines.RemoveAt(i); continue; }
            ApplyVine(vine);
        }
        for (int i = 0; i < shots.Count; i++)
        {
            var s = shots[i];
            if (s.Target.Alive && now < s.Arrival) continue;
            shots.RemoveAt(i--);
            if (!s.Target.Alive) continue;
            if (s.FlowerVolley) FlowerImpact(s);
            else BasicHit(s.Source, s.Target, s.Power, s.Cover);
        }
        foreach (var a in actors)
        {
            if (!a.Alive) continue;
            var closest = a.DashTarget ?? FindTarget(a);
            TryCharge(a, closest);
            if (!a.Alive) continue;
            var target = closest!=null && closest.Alive && InRange(a,closest) ? closest : null;
            if (a.Tier>0 && now>=a.NextCast && !a.Has(Modifier.Stun))
            {
                var nearest=Nearby(Enemy(a.Side),a.Position,10d/3,1).FirstOrDefault();
                AutoCast(a,target,nearest);
            }
            if (!a.Alive) continue;
            if (a.DashTarget!=null) continue;
            if (target != null && target.Alive && !a.Has(Modifier.Stun))
            {
                a.FirstContact = true;
                if (now < a.NextAttackMs) continue;
                var bonus = a.FirstHitPending ? rules.Cover : 1;
                a.FirstHitPending = false;
                a.LastAttackMs=now;
                a.AttackTarget=target.Position;
                if (a.Definition.Range == RangeClass.Melee) BasicHit(a, target, a.CurrentAttack, bonus);
                else
                {
                    var shot=new Shot(a,target,a.Position,now,now+(long)Math.Ceiling(Math.Sqrt(Distance(a,target))*100),
                        a.CurrentAttack,bonus);
                    shots.Add(shot);
                    ShotFired?.Invoke(shot);
                }
                a.NextAttackMs = now + (long)Math.Ceiling(1000 / a.Rate);
            }
        }
        FlushHealing();
        foreach (var a in actors)
        {
            if (!a.Alive) Army(a.Side).Remove(a.Id);
            else if (BattlefieldLayout.DistanceToEnemyGate(a)<=1e-9)
            {
                if (a.King==null) breach(a.Side,a);
                else Army(a.Side).Remove(a.Id);
                a.Hp = 0;
            }
        }
    }

    private void ApplyVine(VinePatch vine)
    {
        foreach (var enemy in Nearby(Enemy(vine.Source.Side),vine.Center,VineRadius,99))
        {
            enemy.Grant("劲草",Modifier.Slow,vine.Slow,now,vine.Source.VineSlowDurationMs);
            if (vine.Entered.Add(enemy.Id))
                enemy.Grant("藤蔓定身",Modifier.Root,1,now,vine.End-now>2000 && vine.Source.Learned("E2-A",2)?1500:1000);
        }
    }

    private void Tick(SoldierState a)
    {
        if (a.WallRefreshAt>0 && now>=a.WallRefreshAt)
        {
            a.Grant("不堕之墙",Modifier.Shield,Round(a.MaxHp*.1),now,3000,a);
            a.WallRefreshAt=now+6000;
        }
        if (a.ThunderEnd!=0 && now>=a.ThunderEnd)
        {
            a.ThunderEnd=0;
            a.ThunderHits=0;
            a.Charged=false;
        }
        if (a.Definition.Id=="E3") Thorns(a);
        if (a.Definition.Id == "E6" && a.Alive && !a.BearForm && (a.FirstContact || a.Health < .6) && a.Hp > 0)
            TransformBear(a);
        if (a.Definition.Id == "E5" && now >= a.BaseHealReadyAt)
        {
            Moon(a);
            a.BaseHealReadyAt = now + 6000;
        }
        if (a.Definition.Id == "O6" && now >= a.TotemReadyAt)
        {
            Totem(a);
            a.TotemReadyAt = now + 10000;
        }
        for (int i = a.Effects.Count-1; i >= 0; i--)
        {
            var e = a.Effects[i];
            if (now >= e.Next && e.Next <= e.End)
            {
                if (e.Kind == Modifier.Poison) Damage(e.Source!, a, e.Power, 1);
                if (e.Kind == Modifier.Bleed)
                {
                    Trigger(PassiveEvent.Bleed,e.Source!,a);
                    Damage(e.Source!, a, a.MaxHp * (a.Active("O3-A2")?3:e.Power) / 100d, 1);
                }
                if (e.Kind == Modifier.Regen) Restore(a, e.Power, e.Source ?? a);
                e.Next += 1000;
            }
            if (now >= e.End) a.Effects.RemoveAt(i);
        }
    }

    private void TryCharge(SoldierState a, SoldierState? nearest)
    {
        if (a.Definition.Id!="H3") return;
        if (nearest==null || !nearest.Alive || a.Has(Modifier.Stun) || a.Has(Modifier.Root))
        {
            a.DashTarget=null;
            return;
        }
        if (a.DashTarget==null)
        {
            if (now<a.ChargeReadyAt || Math.Sqrt(SeparationSquared(a,nearest))>a.ChargeRange*BattlefieldLayout.PixelsPerUnit) return;
            a.FirstContact=true;
            a.LastChargeMs=now;
            a.ChargeReadyAt=now+a.ChargeCooldownMs;
            if (!InRange(a,nearest))
            {
                a.DashTarget=nearest;
                Trigger(PassiveEvent.Charge,a,nearest);
                return;
            }
        }
        if (!InRange(a,nearest)) return;
        a.DashTarget=null;
        Trigger(PassiveEvent.BurstStrike,a,nearest);
        bool killed=false;
        if (a.Learned("H3-A")) a.Grant("冲锋护体",Modifier.Taken,-20,now,3000,a);
        Damage(a, nearest, a.CurrentAttack, a.ChargeMultiplier);
        if (a.ChargeSplashPercent > 0)
            foreach (var other in Nearby(Enemy(a.Side), nearest.Position, 2d/3, 2, x => x != nearest))
            {
                Trigger(PassiveEvent.Splash,a,other);
                Damage(a, other, a.CurrentAttack, a.ChargeSplashPercent / 100d);
                killed|=!other.Alive;
            }
        if (a.ChargeRefreshOnKill && (killed || !nearest.Alive))
            a.ChargeReadyAt = now;
        nearest.Grant("破阵眩晕", Modifier.Stun, 1, now, 600);
    }

    internal void Restore(SoldierState unit, double amount, SoldierState? source = null, SoldierState? drained = null)
        => healing.Add((unit, amount, source, drained));
    internal void FlushHealing()
    {
        foreach (var (target,amount,source,drained) in healing)
        {
            if (!target.Alive) continue;
            var healed = Math.Min(target.MaxHp - target.Hp, Round(amount * target.Factor(Modifier.Heal)));
            target.Hp += healed;
            if (healed>0 && drained!=null) Trigger(PassiveEvent.Leech,target,drained);
            if (source != null) source.HealingDone += healed;
        }
        healing.Clear();
    }
    internal int Damage(SoldierState? a, SoldierState b, double power, double coefficient, int pierce = 0,
        Side caster = Side.Player)
    {
        if (!b.Alive) return 0;
        var type = a?.RuntimeAttackType ?? a?.Definition.AttackType ?? AttackType.Magic;
        if (a?.Definition.Id == "H6") pierce += a.PassiveOr(15);
        var scale=coefficient*b.Factor(Modifier.Taken)*Protection(b);
        if (type==AttackType.Pierce) scale*=b.Factor(Modifier.Pierce);
        if (type==AttackType.Magic) scale*=b.Factor(Modifier.Magic);
        if (a!=null)
        {
            scale*=a.Factor(Modifier.Outgoing);
            if (a.Definition.Id=="O4" && b.Definition.Flying) scale*=1+a.AirAttackPercent/100d;
            if (a.Definition.Id=="O5" && b.Health<=(b.Active("O5-A1",Modifier.Heal) ? .6 : .5))
                scale*=1+((b.Health<.2?a.ExecuteCriticalPercent:a.ExecuteLowPercent)+(b.Active("O5-B1",Modifier.Slow)?10:0))/100d;
            if (b.Effect("E7-B1")?.Source==a) pierce+=10;
        }
        var firstH1Damage = b.Definition.Id == "H1" && !b.FirstDamageTaken;
        if (firstH1Damage)
        {
            b.Shield += (int)Math.Floor(b.MaxHp * .10 + .5);
            if (b.Learned("H1-A"))
            {
                b.Shield+=Round(b.MaxHp*.2);
                b.ShieldWall=b.Position;
                if (b.Tier==2) b.WallRefreshAt=now+6000;
            }
            b.FirstDamageTaken = true;
            Trigger(PassiveEvent.Shield,b);
        }
        if (b.Definition.Id == "H1" && !firstH1Damage && random.NextDouble() < .05)
        {
            Trigger(PassiveEvent.Parry,b);
            return 0;
        }
        var damage = Combat.ResolveHit(power,type,b.Definition.ArmorType,b.CurrentArmor-pierce,rules,scale).Damage;
        if (b.Learned("H2-B"))
        {
            var guard=Army(b.Side).Values.FirstOrDefault(x=>x.King==b && x.Alive);
            if (guard!=null)
            {
                int share=Round(damage*.2);
                damage-=share;
                ApplyDamage(a,guard,share,caster);
            }
        }
        return ApplyDamage(a,b,damage,caster);
    }

    private int ApplyDamage(SoldierState? a,SoldierState b,int damage,Side caster)
    {
        var shieldBefore = b.TotalShield;
        var accountedDamage = Math.Min(damage, b.Hp + shieldBefore);
        int lost = Math.Min(b.Hp, b.Absorb(damage));
        var shielded = Math.Min(accountedDamage, shieldBefore);
        if (a != null) a.DamageDone += accountedDamage;
        b.DamageTaken += lost;
        b.ShieldedDamage += shielded;
        b.LastAttacker = a;
        b.Hp -= lost;
        bool killedByHit=!b.Alive;
        b.LastDamage = lost;
        b.LastHitMs = now;
        b.HitsTaken++;
        if (a?.Definition.Id=="O1" && a.Alive && lost>0)
        {
            int drain=(a.LeechUntil>now?a.LeechPercent:0)+(a.Active("O1-A2",Modifier.Shield)?10:0);
            if (drain>0) Restore(a,lost*drain/100d,a,b);
        }
        if (b.Alive && b.Definition.Id=="O1" && b.Health<=.5 && !b.BloodRageApplied)
        {
            b.BloodRageApplied=true;
            Trigger(PassiveEvent.BloodRage,b);
            b.LeechUntil=now+(b.PassiveExtra ?? 3)*1000L;
            b.LeechPercent=15;
        }
        if (b.Alive && b.Definition.Id == "O2" && (now >= b.TauntReadyAt || b.Active("O2-B1",Modifier.Armor)))
        {
            var taunted=Nearby(Enemy(b.Side),b.Position,5d/3,4).ToArray();
            foreach (var enemy in taunted)
            {
                enemy.TauntTargetId = b.Id;
                enemy.TauntUntil = now + 2000;
            }
            b.Grant("嘲讽减伤", Modifier.Taken, -12, now, 2000);
            Trigger(PassiveEvent.Roar,b);
            b.TauntReadyAt = now + 8000;
            if (b.Learned("O2-A"))
                foreach (var enemy in taunted)
                    Damage(b,enemy,b.CurrentAttack,1.5);
        }
        if (b.Alive && b.Definition.Id=="E3" && now>=b.ThornReadyAt)
        {
            b.ThornHits++;
            Thorns(b);
        }
        if (killedByHit)
        {
            if (a?.Alive==true && a.Learned("O1-B",3))
            {
                Restore(a,a.MaxHp*.12,a);
                a.Grant("开路",Modifier.Rate,25,now,3000,a);
            }
            if (b.Definition.Id=="E2")
            {
                var vine=new VinePatch(b,b.Position,now+(b.PassiveExtra ?? 4)*1000L,b.VineSlow);
                vines.Add(vine);
                ApplyVine(vine);
                Trigger(PassiveEvent.Vines,b);
            }
            if (b.King?.Tier==2) b.King.Ready[0]=0;
            kill(a?.Side ?? caster,b);
        }
        return lost;
    }

    private const int BearHealth = 420;

    private void TransformBear(SoldierState a)
    {
        if (a.BearForm) return;
        var ratio = a.Health;
        a.BearForm = true;
        a.TransformedAt = now;
        Trigger(PassiveEvent.Transform,a);
        var bear = a.BaseDefinition with { MaxHp = BearHealth, Attack = 30, AttacksPerSecond = .80, Armor = 16, AttackType = AttackType.Pierce };
        if (a.Route != null)
            bear = a.Route.Tiers[a.Tier-1].ApplyBear(bear);
        a.Definition = bear;
        a.MaxHp = bear.MaxHp;
        a.Attack = bear.Attack;
        a.RuntimeRate = bear.AttacksPerSecond;
        a.RuntimeArmor = bear.Armor;
        a.RuntimeAttackType = bear.AttackType;
        a.Hp = Math.Min(a.MaxHp, (int)Math.Floor(a.MaxHp * ratio + .5));
        Restore(a, a.MaxHp * .15, a);
    }

    internal void BasicHit(SoldierState a, SoldierState b, double power, double cover)
    {
        if (!b.Alive) return;
        a.Hits++;
        BasicImpact?.Invoke(a,b);
        a.Streak = a.LastVictim == b.Id ? a.Streak + 1 : 1;
        a.LastVictim = b.Id;
        string id=a.Definition.Id;
        bool marked=b.BloodMarkUntil>now;
        bool bleeding=b.Has(Modifier.Bleed) && a.Learned("O3-A");
        double multiplier=cover;
        if (id=="O4" && a.Hits%4==0) multiplier*=1.5;
        if (a.SprintAttack) { Trigger(PassiveEvent.SprintHit,a,b); multiplier*=1.3; a.SprintAttack=false; }
        if (a.Charged && now<a.ThunderEnd) { multiplier*=1.6; a.Charged=false; }
        if (a.Learned("H4-A") && (LongShot(a,b) || b.Active("H4-A2")))
        {
            Trigger(PassiveEvent.LongArrow,a,b);
            multiplier*=b.Active("H4-A2")?1.4:1.2;
        }
        if (id=="O7")
        {
            if (a.Hits==1 && a.Learned("O7-A",2) &&
                Army(b.Side).Values.Any(x=>x.Alive && x!=b && b.Position.Within(x.Position,4d/3)))
                a.Grant("O7-A2",Modifier.Shield,Round(a.MaxHp*.25),now,4000,a);
            BatHit(a,b,power,multiplier,marked);
            MarkBat(a,b);
            if (marked && a.Learned("O7-A"))
            {
                affected.Clear();
                Affect(b);
                foreach (var x in Nearby(b.Side,b.Position,1,2,x=>x!=b && x.BloodMarkUntil<=now))
                {
                    Affect(x);
                    MarkBat(a,x);
                }
                SkillCast?.Invoke(now,"O7-A1",a,affected,b.Position);
                BatHit(a,b,power,.8,true);
            }
            return;
        }
        double primaryPower=power;
        if (a.Definition.Range==RangeClass.Ranged && a.Route!=null && a.Tier==a.Route.Tiers.Count && b.Tier>0)
        {
            int baseHp=b.BearForm ? BearHealth : b.BaseDefinition.MaxHp;
            primaryPower+=Math.Min(power*.3,Math.Max(0,b.MaxHp-baseHp)*.02);
        }
        int actual=Damage(a,b,primaryPower,multiplier);
        if (id=="E4" && b.Alive) Seed(a,b,power,false);
        if (id=="H4" && ++a.ArrowHits>=(now<a.RapidEnd?3:4))
        {
            a.ArrowHits=0;
            Damage(a,b,power,multiplier);
        }
        if (a.Learned("H1-B") && ++a.SlashHits==3)
        {
            a.SlashHits=0;
            Trigger(PassiveEvent.BurstStrike,a,b);
            Damage(a,b,power,1+Math.Min(3,a.Slashes++)*.2);
            if (a.Tier>=2)
                foreach (var x in Nearby(b.Side,b.Position,2d/3,a.Tier==3?3:1,x=>x!=b))
                {
                    Damage(a,x,power,1);
                    Trigger(PassiveEvent.Slash,a,x);
                    x.Grant("横挑",Modifier.Rate,-20,now,2000,a);
                }
        }
        if (a.Learned("O2-B",2) || a.Learned("E3-B",2))
            foreach (var other in Nearby(b.Side,b.Position,1,2,x=>x!=b))
                Damage(a,other,power,.65);
        if (id=="O3")
        {
            if (bleeding)
            {
                Trigger(PassiveEvent.BloodClaw,a,b);
                actual+=Damage(a,b,power,.4);
                Restore(a,actual*.6,a);
            }
            Trigger(PassiveEvent.Wound,a,b);
            b.Grant("流血",Modifier.Bleed,2,now,a.WoundDurationMs,a);
            if (a.Tier==2)
                foreach (var other in Nearby(b.Side,b.Position,1,2,x=>x!=b))
                    other.Grant("流血",Modifier.Bleed,2,now,a.WoundDurationMs,a);
        }
        if (now<a.ThunderEnd && a.Alive && ++a.ThunderHits==3)
        {
            affected.Clear();
            Thunder(a);
            SkillCast?.Invoke(now,a.Learned("H7-A")?"H7-A1":"H7-B1",a,affected,a.ThunderCenter);
        }
        switch (a.Definition.Id)
        {
            case "H5":
                Trigger(PassiveEvent.Burst,b);
                double radius=fires.Any(f=>f.Source.Side==a.Side && f.Center.Within(b.Position,FireRadius))?4d/3:2d/3;
                foreach (var other in Nearby(b.Side,b.Position,radius,2,x=>x!=b))
                {
                    Trigger(PassiveEvent.Ember,b,other);
                    Damage(a,other,power,a.PassiveOr(45)/100d);
                }
                break;
            case "H6":
                Trigger(PassiveEvent.ArmorPierce,a,b);
                if (a.Learned("H6-A"))
                    foreach (var other in Behind(a,b,4d/3,2)) Damage(a,other,power,.75);
                if (a.Learned("H6-B") && !b.Alive)
                    foreach (var other in Nearby(b.Side,a.Position,a.Definition.Reach,1)) Damage(a,other,power,1);
                break;
            case "H7" when a.Hits % 3 == 0:
                var from = b;
                foreach (var other in Nearby(b.Side,b.Position,4d/3,2,x=>x!=b))
                {
                    Damage(a,other,power,a.PassiveOr(65)/100d);
                    LightningJump?.Invoke(now,from,other);
                    from = other;
                }
                break;
            case "E1":
                foreach (var other in Behind(a,b,a.Active("E1-A1")?2:4d/3,a.PierceCount))
                {
                    Trigger(PassiveEvent.Pierce,b,other);
                    Damage(a,other,power,a.PiercePercent/100d);
                }
                break;
            case "E7":
                var previous=b;
                foreach (var other in Nearby(b.Side,b.Position,a.Active("E7-A1")?2:4d/3,a.PassiveOr(2),x=>x!=b))
                {
                    Trigger(PassiveEvent.Ricochet,previous,other);
                    Damage(a,other,power,.50);
                    previous=other;
                }
                break;
            case "O2": break;
        }
    }

    private IEnumerable<SoldierState> Nearby(Side side, Vec2 center, double radius, int count,
        Func<SoldierState,bool>? filter = null, Func<SoldierState,double>? order = null)
    {
        var candidates = Army(side).Values.Where(x=>x.Alive && center.Within(x.Position,radius) &&
            (filter == null || filter(x)));
        return candidates.OrderBy(order ?? (x=>center.DistanceSquared(x.Position))).ThenBy(x=>x.Id).Take(count);
    }
    private IEnumerable<SoldierState> Friends(SoldierState a,double radius,int count,Func<SoldierState,bool>? filter = null)
        => Nearby(a.Side,a.Position,radius,count,x=>x!=a && (filter==null || filter(x)),x=>x.Health);
}
}
