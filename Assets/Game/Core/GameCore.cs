#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace ClashOfKingdoms
{

public enum Side { Player, Computer }
public enum Difficulty { Easy, Normal, Hard }
public enum RangeClass { Melee, Ranged }
public enum AttackType { Normal, Pierce, Magic }
public enum ArmorType { Light, Medium, Heavy }
public enum Phase { DeckSelection, Preparation, Battle, Finished }
public enum LedgerKind { Build, Upgrade, Spell, SellRefund, RoundReward, ComebackBonus, KillReward, BreachReward }
public enum OutcomeKind { Elimination, Draw, Deadline }
public enum StrategyKind { Charge, Hold }
public readonly struct Outcome : IEquatable<Outcome>
{
    public OutcomeKind Kind { get; }
    public Side? Winner { get; }
    public Outcome(OutcomeKind kind, Side? winner) { Kind = kind; Winner = winner; }
    public bool Equals(Outcome other) => Kind == other.Kind && Winner == other.Winner;
    public override bool Equals(object? obj) => obj is Outcome other && Equals(other);
    public override int GetHashCode() => HashCode.Combine((int)Kind, Winner);
}
public readonly struct HitResult : IEquatable<HitResult>
{
    public int Damage { get; }
    public int ShieldLoss { get; }
    public int HpLoss { get; }
    public bool Lethal { get; }
    public HitResult(int damage, int shieldLoss, int hpLoss, bool lethal) { Damage = damage; ShieldLoss = shieldLoss; HpLoss = hpLoss; Lethal = lethal; }
    public bool Equals(HitResult other) => Damage == other.Damage && ShieldLoss == other.ShieldLoss && HpLoss == other.HpLoss && Lethal == other.Lethal;
    public override bool Equals(object? obj) => obj is HitResult other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Damage, ShieldLoss, HpLoss, Lethal);
}
public readonly struct CombatEvent : IEquatable<CombatEvent>
{
    public long AtMs { get; }
    public Side Side { get; }
    public long SoldierId { get; }
    public string UnitId { get; }
    public int Cost { get; }
    public bool Breach { get; }
    public Side? AttackerSide { get; }
    public CombatEvent(long atMs, Side side, long soldierId, string unitId, int cost, bool breach, Side? attackerSide)
    { AtMs = atMs; Side = side; SoldierId = soldierId; UnitId = unitId; Cost = cost; Breach = breach; AttackerSide = attackerSide; }
    public bool Equals(CombatEvent other) => AtMs == other.AtMs && Side == other.Side && SoldierId == other.SoldierId && UnitId == other.UnitId && Cost == other.Cost && Breach == other.Breach && AttackerSide == other.AttackerSide;
    public override bool Equals(object? obj) => obj is CombatEvent other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(AtMs, (int)Side, SoldierId, UnitId, Cost, Breach, AttackerSide);
}
public sealed record SideReport(Side Side, int Hp, int Gold, int Statues, int Spawned, int Kills, int Breaches, int HpLoss);
public sealed record HeroCombatReport(Side Side, string UnitId, string Name, string Kingdom, string Role, int Cost,
    int Spawned, int DamageDone, int HealingDone, int DamageTaken, int ShieldedDamage, int BuffApplications,
    int BuffScore, int Kills, int Deaths, int Breaches)
{
    public int Impact => DamageDone + HealingDone + ShieldedDamage + BuffScore;
    public double ImpactPerUnit => Spawned > 0 ? (double)Impact / Spawned : 0;
}
public sealed record FinalReport(long DurationMs, int Wave, Outcome Outcome, IReadOnlyList<SideReport> Sides,
    IReadOnlyList<LedgerEntry> Ledger, IReadOnlyList<CombatEvent> Events, IReadOnlyList<HeroCombatReport> Heroes);
public sealed record UserSettings(double Volume, bool Fullscreen, bool ShowDamage, bool ScreenShake, int Width, int Height)
{
    public int BattleVolume { get; init; } = 100;
    public int MusicVolume { get; init; } = 100;
    public int NoticeVolume { get; init; } = 100;
    public static UserSettings Default => new(.8, false, true, false, 1280, 720);
    public bool Validate(out string error)
    {
        if (double.IsNaN(Volume) || Volume < 0 || Volume > 1 ||
            BattleVolume is <0 or >100 || MusicVolume is <0 or >100 || NoticeVolume is <0 or >100)
        { error = "音量超出范围"; return false; }
        if ((Width, Height) is not (1920, 1080) and not (1280, 720)) { error = "只支持 1920x1080 或 1280x720"; return false; }
        error = string.Empty; return true;
    }
}
public sealed class SettingsStore
{
    private readonly string _path;
    public SettingsStore(string? path = null) { _path = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClashOfKingdoms", "settings.json"); }
    public UserSettings Load()
    {
        try
        {
            if (!File.Exists(_path)) return UserSettings.Default;
            var parts = File.ReadAllText(_path).Split('|');
            if (parts.Length is not (6 or 9)) return UserSettings.Default;
            var value = new UserSettings(double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
                bool.Parse(parts[1]), bool.Parse(parts[2]), bool.Parse(parts[3]), int.Parse(parts[4]), int.Parse(parts[5]));
            if (parts.Length==9)
                value=value with { BattleVolume=int.Parse(parts[6]),MusicVolume=int.Parse(parts[7]),NoticeVolume=int.Parse(parts[8]) };
            return value.Validate(out _) ? value : UserSettings.Default;
        }
        catch { return UserSettings.Default; }
    }
    public bool Save(UserSettings value, out string error)
    {
        if (!value.Validate(out error)) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, string.Join("|", value.Volume.ToString(System.Globalization.CultureInfo.InvariantCulture), value.Fullscreen, value.ShowDamage, value.ScreenShake, value.Width, value.Height,
                value.BattleVolume, value.MusicVolume, value.NoticeVolume));
            return true;
        }
        catch (Exception exception) { error = exception.Message; return false; }
    }
}

public readonly struct Cell : IEquatable<Cell>
{
    public int Row { get; }
    public int Col { get; }
    public Cell(int row, int col) { Row = row; Col = col; }
    public bool Equals(Cell other) => Row == other.Row && Col == other.Col;
    public override bool Equals(object? obj) => obj is Cell other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Row, Col);
}
public readonly struct Vec2 : IEquatable<Vec2>
{
    public double X { get; }
    public double Y { get; }
    public Vec2(double x, double y) { X = x; Y = y; }
    internal bool Within(Vec2 other,double radius) => DistanceSquared(other)<=radius*radius+1e-12;
    public double DistanceSquared(Vec2 other) { var dx = X - other.X; var dy = Y - other.Y; return dx * dx + dy * dy; }
    public bool Equals(Vec2 other) => X.Equals(other.X) && Y.Equals(other.Y);
    public override bool Equals(object? obj) => obj is Vec2 other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(X, Y);
}

public sealed record UnitDefinition(
    string Id,
    string Name,
    string Kingdom,
    RangeClass Range,
    int Cost,
    int MaxHp,
    int Attack,
    double AttacksPerSecond,
    double Speed,
    double Reach,
    AttackType AttackType,
    ArmorType ArmorType,
    int Armor,
    string Passive, string Description, string Role, bool Flying);

public static class DeckValidator
{
    public static bool Validate(RuleConfig rules, IReadOnlyList<string> ids, out string error)
    {
        if (ids.Count != 7) { error = "卡组必须包含 7 张不同兵种卡"; return false; }
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Count || ids.Any(id => !rules.Units.ContainsKey(id))) { error = "卡组包含重复或未知兵种"; return false; }
        var melee = ids.Count(id => rules.Units[id].Range == RangeClass.Melee);
        if (melee is not (3 or 4)) { error = "近战与远程比例必须为 3:4 或 4:3"; return false; }
        error = string.Empty; return true;
    }
}

public static class Economy
{
    public static int RoundReward(int baseGold, int round) => (int)Math.Floor((baseGold * (100 + 3L * round) + 50) / 100.0);
    public static int ComebackRoundBonus(int reward, int behindHp, int aheadHp)
    {
        var gap = aheadHp - behindHp;
        var percent = gap >= 45 ? 45 : gap >= 30 ? 30 : gap >= 15 ? 15 : 0;
        return (reward * percent + 50) / 100;
    }
    public static int KillReward(int cost, bool comeback = false) => (cost + 49) / 50 + (comeback ? 1 : 0);
    public static int BreachReward(int cost) => KillReward(cost) * 2;
    public static int BreachDamage(string unitId) => unitId switch
    {
        "H1" or "H3" or "H4" or "E1" or "E2" or "E4" or "O1" or "O3" or "O5" => 1,
        "H7" => 3,
        _ => 2
    };
}

public static class Combat
{
    public static HitResult ResolveHit(double attack, AttackType attackType, ArmorType armorType, int armor, RuleConfig rules, double skillMultiplier = 1, double firstHitMultiplier = 1)
    {
        var effectiveArmor = Math.Max(0, armor);
        var counter = rules.Counters[attackType][armorType];
        var raw = attack * counter * skillMultiplier * firstHitMultiplier * 75d / (75d + effectiveArmor);
        var damage = raw <= 0 ? 0 : Math.Max(1, (int)Math.Floor(raw));
        return new HitResult(damage, 0, damage, false);
    }
}

public sealed record RoundReport(int Wave, Side Side, int Reward, int ComebackGold, int Kills, int BreachGold, int Breaches, int LostHp);
public sealed record LedgerEntry(Side Side, LedgerKind Kind, int Requested, int Applied, int Overflow, int Balance);
public sealed class SideState
{
    public Side Side { get; }
    public int Hp { get; set; } = RuleConfig.InitialHp;
    public int Gold { get; set; }
    public IReadOnlyList<string> Deck { get; internal set; } = Array.Empty<string>();
    public Dictionary<Cell, StatueState> Statues { get; } = new();
    public Dictionary<long, SoldierState> Soldiers { get; } = new();
    internal Dictionary<SpellKind,long> SpellReady { get; } = new();
    internal int FirstEntry, StartHp = RuleConfig.InitialHp;
    public int Spawned { get; internal set; }
    public List<LedgerEntry> Ledger { get; } = new();
    internal SideState(Side side, int gold) { Side = side; Gold = gold; }
}
public sealed class StatueState
{
    public long Id { get; }
    public Side Side { get; }
    public string UnitId { get; }
    public Cell Cell { get; internal set; }
    public bool HasSpawned { get; internal set; }
    public long QuoteVersion => HasSpawned ? 1 : 0;
    public string? EvolutionRouteId { get; internal set; }
    public int EvolutionTier { get; internal set; }
    public StatueState(long id, Side side, string unitId, Cell cell) { Id = id; Side = side; UnitId = unitId; Cell = cell; }
}
public sealed partial class SoldierState
{
    public long Id { get; }
    public Side Side { get; }
    public long StatueId { get; }
    public UnitDefinition Definition { get; internal set; }
    public UnitDefinition BaseDefinition { get; }
    public Vec2 Position { get; set; }
    public int Hp { get; set; }
    public int Shield { get; set; }
    public int DamageDone { get; internal set; }
    public int HealingDone { get; internal set; }
    public int DamageTaken { get; internal set; }
    public int ShieldedDamage { get; internal set; }
    public int BuffApplications { get; internal set; }
    public int BuffScore { get; internal set; }
    public int Kills { get; internal set; }
    public int Deaths { get; internal set; }
    public int Breaches { get; internal set; }
    public EvolutionRoute? Route { get; internal set; }
    public int Tier { get; internal set; }
    public int PassiveValue { get; internal set; }
    internal int? PassiveExtra => Route?.Tiers[Tier-1].PassiveExtra;
    public int PassiveOr(int defaultValue) => PassiveValue > 0 ? PassiveValue : defaultValue;
    public bool FirstHitPending { get; set; }
    public double AttackIntervalMultiplier { get; set; } = 1;
    public IReadOnlyList<string> FormationIds { get; internal set; } = Array.Empty<string>();
    public long ChargeUntilMs { get; internal set; }
    public long HoldUntilMs { get; internal set; }
    public int MaxHp { get; internal set; }
    public int Attack { get; internal set; }
    internal double RuntimeRate { get; set; }
    internal int RuntimeArmor { get; set; }
    internal AttackType RuntimeAttackType { get; set; }
    internal bool BearForm { get; set; }
    internal bool FirstContact { get; set; }
    internal bool FirstDamageTaken { get; set; }
    internal bool LowHealthTriggered { get; set; }
    internal bool DeathVineCreated { get; set; }
    internal int HitsTaken { get; set; }
    internal long BloodMarkUntil { get; set; }
    internal long LeechUntil { get; set; }
    internal int LeechPercent { get; set; }
    internal int WoundDurationMs { get; set; } = 5000;
    internal int VineSlow { get; set; } = 35;
    internal int VineSlowDurationMs { get; set; } = 250;
    internal int PierceCount { get; set; } = 1;
    internal int PiercePercent { get; set; } = 60;
    internal int ThornHits { get; set; }
    internal int ThornThreshold { get; set; } = 5;
    internal long ThornReadyAt { get; set; }
    internal long TauntUntil { get; set; }
    internal long TauntTargetId { get; set; }
    internal long WallRefreshAt { get; set; }
    internal long TauntReadyAt { get; set; }
    internal long ChargeReadyAt { get; set; }
    internal int ChargeCooldownMs { get; set; } = 8000;
    internal const int DashDurationMs=250;
    internal long LastChargeMs { get; set; } = -1;
    internal SoldierState? DashTarget { get; set; }
    internal double ChargeRange { get; set; } = 10d/3;
    internal double ChargeMultiplier { get; set; } = 1.5;
    internal int ChargeSplashPercent { get; set; }
    internal bool ChargeRefreshOnKill { get; set; }
    internal long BaseHealReadyAt { get; set; }
    internal long TotemReadyAt { get; set; }
    internal int TotemDurationMs { get; set; } = 5000;
    internal bool BloodRageApplied { get; set; }
    internal bool FirstShieldPrepared { get; set; }
    internal SoldierState? LastAttacker { get; set; }
    internal int LastFastSlashHit { get; set; }
    internal int LastEventHits { get; set; }
    internal int HealPercent { get; set; } = 8;
    internal int BloodRageAttackPercent { get; set; } = 30;
    internal int BloodRageRatePercent { get; set; } = 20;
    internal int AirAttackPercent { get; set; } = 50;
    internal int ExecuteLowPercent { get; set; } = 30;
    internal int ExecuteCriticalPercent { get; set; } = 60;
    internal int VineRootMs { get; set; } = 1000;
    internal int VineDurationMs { get; set; } = 4000;
    internal int PassiveTierValue { get; set; }
    public long NextAttackMs { get; set; }
    public bool Alive => Hp > 0;
    public SoldierState(long id, Side side, long statueId, UnitDefinition definition, Vec2 position, int maxHp, int attack)
        : this(id, side, statueId, definition, definition, position, maxHp, attack) { }
    public SoldierState(long id, Side side, long statueId, UnitDefinition definition, UnitDefinition baseDefinition,
        Vec2 position, int maxHp, int attack)
    {
        Id = id; Side = side; StatueId = statueId; Definition = definition; BaseDefinition = baseDefinition;
        Position = position; MaxHp = maxHp; Attack = attack; Hp = maxHp; RuntimeRate = definition.AttacksPerSecond;
        RuntimeArmor = definition.Armor; RuntimeAttackType = definition.AttackType;
    }
}

public sealed partial class GameController
{
    private readonly RuleConfig _rules;
    private readonly Random _random;
    private readonly Dictionary<Side, SideState> _sides;
    private long _nextStatueId = 1;
    private long _nowMs;
    private bool _finished;
    private readonly List<CombatEvent> _combatEvents = new();
    private readonly List<SoldierState> _combatants = new();
    private readonly Dictionary<Side, long> _strategyReadyAt = new() { [Side.Player] = 0, [Side.Computer] = 0 };
    public Phase Phase { get; private set; } = Phase.DeckSelection;
    public int Wave { get; private set; }
    public long NowMs => _nowMs;
    public Outcome? Outcome { get; private set; }
    public int FinalReportCount { get; private set; }
    public FinalReport? Report { get; private set; }
    public IReadOnlyList<CombatEvent> CombatEvents => _combatEvents;
    public IReadOnlyDictionary<Side, SideState> Sides => _sides;
    public event Action? StateChanged;
    internal event Action<long,SoldierState>? SoldierKilled;
    internal event Action<SoldierState,SoldierState>? BasicImpact
    {
        add => _field.BasicImpact += value;
        remove => _field.BasicImpact -= value;
    }
    internal event Action<Shot>? ShotFired
    {
        add => _field.ShotFired += value;
        remove => _field.ShotFired -= value;
    }
    internal event Action<long,string,SoldierState,IReadOnlyList<SoldierState>,Vec2> SkillCast
    {
        add => _field.SkillCast += value;
        remove => _field.SkillCast -= value;
    }
    internal event Action<long,PassiveEvent,SoldierState,SoldierState>? PassiveTriggered
    {
        add => _field.PassiveTriggered += value;
        remove => _field.PassiveTriggered -= value;
    }
    internal event Action<long,SoldierState,SoldierState>? LightningJump
    {
        add => _field.LightningJump += value;
        remove => _field.LightningJump -= value;
    }
    private readonly Battlefield _field;
    public IReadOnlyList<Shot> Shots => _field.Shots;
    internal IReadOnlyList<SkillZone> Zones => _field.Zones;
    public IReadOnlyList<FireZone> Fires => _field.Fires;
    public GameController(RuleConfig rules, Random? random = null) { _rules = rules; _random = random ?? new Random(); _sides = new Dictionary<Side, SideState> { [Side.Player] = new(Side.Player, 0), [Side.Computer] = new(Side.Computer, 0) }; _field = new Battlefield(rules,_sides,ResolveKill,ResolveBreach,_random); }
    public SideState GetSide(Side side) => _sides[side];
    public void SetDeckForTest(Side side, IReadOnlyList<string> deck) => _sides[side].Deck = deck.ToArray();
    public bool ConfirmDeck(IReadOnlyList<string> playerDeck, Difficulty difficulty, out string error)
    {
        if (Phase != Phase.DeckSelection) { error = "卡组已确认"; return false; }
        if (!DeckValidator.Validate(_rules, playerDeck, out error)) return false;
        var computerDeck = difficulty switch
        {
            Difficulty.Hard => DeckDrawer.DrawHard(_rules, playerDeck, _random),
            Difficulty.Normal => DeckDrawer.DrawNormal(_rules, _random),
            _ => DeckDrawer.Draw(_rules, _random)
        };
        if (!DeckValidator.Validate(_rules, computerDeck, out error)) return false;
        _sides[Side.Player].Deck = playerDeck.ToArray(); _sides[Side.Computer].Deck = computerDeck;
        _sides[Side.Player].Gold = _rules.BaseGold * 7; _sides[Side.Computer].Gold = _rules.BaseGold * 7;
        Phase = Phase.Preparation; StateChanged?.Invoke(); return true;
    }
    public bool Build(Side side, string unitId, Cell cell, out string error)
    {
        if (!CanAcceptBuild(out error)) return false;
        var state = _sides[side];
        if (!state.Deck.Contains(unitId, StringComparer.Ordinal)) { error = "兵种不在卡组"; return false; }
        if (!IsValidCell(cell)) { error = "格位越界"; return false; }
        if (state.Statues.ContainsKey(cell)) { error = "格位已占用"; return false; }
        var unit = _rules.Units[unitId];
        if (!TrySpend(state, LedgerKind.Build, unit.Cost, out error)) return false;
        var statue = new StatueState(_nextStatueId++, side, unitId, cell); state.Statues.Add(cell, statue); error = string.Empty; StateChanged?.Invoke(); return true;
    }
    public bool Move(Side side, long statueId, Cell target, out string error)
    {
        if (!CanAcceptBuild(out error)) return false;
        if (!TryFindStatue(side, statueId, out var statue, out var source, out error)) return false;
        if (statue.HasSpawned) { error = "首产后不能移动"; return false; }
        if (!IsValidCell(target)) { error = "格位越界"; return false; }
        if (_sides[side].Statues.ContainsKey(target)) { error = "格位已占用"; return false; }
        _sides[side].Statues.Remove(source); statue.Cell = target; _sides[side].Statues.Add(target, statue); error = string.Empty; StateChanged?.Invoke(); return true;
    }
    public bool Sell(Side side, long statueId, long quoteVersion, out string error)
    {
        if (Phase is not (Phase.Preparation or Phase.Battle)) { error = "当前阶段不可出售"; return false; }
        if (!TryFindStatue(side, statueId, out var statue, out var source, out error)) return false;
        if (statue.QuoteVersion != quoteVersion) { error = "报价已过期"; return false; }
        var cost = _rules.Units[statue.UnitId].Cost;
        var refund = statue.HasSpawned ? cost / 2 : cost;
        _sides[side].Statues.Remove(source); TryPost(_sides[side], LedgerKind.SellRefund, refund, out error); StateChanged?.Invoke(); return true;
    }
    public bool Evolve(Side side, long statueId, string routeId, int targetTier, out string error)
    {
        if (!CanAcceptBuild(out error)) return false;
        if (!TryFindStatue(side, statueId, out var statue, out _, out error)) return false;
        if (!_rules.Evolutions.TryGetValue(statue.UnitId, out var routes) || routes.All(x => x.Id != routeId)) { error = "进化路线不存在"; return false; }
        var route = routes.Single(x => x.Id == routeId);
        if (targetTier != statue.EvolutionTier + 1 || targetTier < 1 || targetTier > route.Tiers.Count) { error = "进化阶数无效"; return false; }
        if (statue.EvolutionRouteId != null && statue.EvolutionRouteId != routeId) { error = "路线已锁定"; return false; }
        var price = route.Tiers[targetTier - 1].Price;
        if (!TrySpend(_sides[side], LedgerKind.Upgrade, price, out error)) return false;
        statue.EvolutionRouteId = routeId; statue.EvolutionTier = targetTier;
        error = $"进化成功，下一波生效"; StateChanged?.Invoke(); return true;
    }

    public bool UseStrategy(Side side, StrategyKind strategy, out string error)
    {
        if (Phase != Phase.Battle) { error = "尚未交战"; return false; }
        if (_nowMs < _strategyReadyAt[side]) { error = "策略冷却中"; return false; }
        var soldiers = _sides[side].Soldiers.Values.Where(x => x.Alive && BattlefieldLayout.IsHome(side, x.Position.X)).ToArray();
        if (soldiers.Length == 0) { error = "己方战场没有可影响的士兵"; return false; }
        foreach (var soldier in soldiers)
        {
            if (strategy == StrategyKind.Charge) soldier.ChargeUntilMs = _nowMs + _rules.ChargeMs;
            else soldier.HoldUntilMs = _nowMs + _rules.HoldMs;
        }
        _strategyReadyAt[side] = _nowMs + _rules.StrategyCooldownMs;
        error = string.Empty; return true;
    }

    public long GetStrategyCooldownRemaining(Side side) => Math.Max(0, _strategyReadyAt[side] - _nowMs);

    public void Advance(long deltaMs)
    {
        if (deltaMs < 0 || _finished || Phase is not (Phase.Preparation or Phase.Battle)) return;
        var target = _nowMs + deltaMs;
        while (_nowMs < target && !_finished)
        {
            var nextBoundary = Wave == 0 ? RuleConfig.PreparationMs : RuleConfig.PreparationMs + RuleConfig.RoundMs * Wave;
            var boundaryStep = Math.Min(target, nextBoundary);
            var combatTarget = Wave==0 ? boundaryStep : _field.NextStep(_nowMs, Math.Min(boundaryStep, _nowMs + 25));
            var elapsed = combatTarget - _nowMs;
            _nowMs = combatTarget;
            if (Wave > 0)
            {
                _field.Step(_nowMs,elapsed);
                CheckEliminationOutcome();
            }
            if (!_finished && _nowMs == nextBoundary) CompleteBoundary();
        }
        StateChanged?.Invoke();
    }
    public long UntilBoundary => RuleConfig.PreparationMs + Wave*RuleConfig.RoundMs - _nowMs;
    private readonly List<RoundReport> _rounds = new();
    public IReadOnlyList<RoundReport> Rounds => _rounds;
    private void CloseRound()
    {
        foreach (var state in _sides.Values)
        {
            if (Wave>0)
            {
                var entries = state.Ledger.Skip(state.FirstEntry).ToArray();
                int Income(LedgerKind kind) => entries.Where(x=>x.Kind==kind).Sum(x=>x.Applied);
                _rounds.Add(new RoundReport(Wave,state.Side,Income(LedgerKind.RoundReward),Income(LedgerKind.ComebackBonus),Income(LedgerKind.KillReward),
                    Income(LedgerKind.BreachReward),entries.Count(x=>x.Kind==LedgerKind.BreachReward),state.StartHp-state.Hp));
            }
            state.FirstEntry=state.Ledger.Count;
            state.StartHp=state.Hp;
        }
    }

    private void CompleteBoundary()
    {
        if (Wave > 0) PostRoundIncome();
        CloseRound();
        if (Wave >= RuleConfig.MaxRounds) { var hp = GetSide(Side.Player).Hp.CompareTo(GetSide(Side.Computer).Hp);
            Finish(OutcomeKind.Deadline, hp == 0 ? (Side?)null : hp > 0 ? Side.Player : Side.Computer); return; }
        Wave++; Phase = Phase.Battle; RecordWaveStart(); SpawnWave();
    }
    private void SpawnWave()
    {
        foreach (var state in _sides.Values)
        {
            var layout = state.Statues.Values.OrderBy(s=>s.Cell.Row).ThenBy(s=>s.Cell.Col).ToArray();
            var formation = EvaluateFormations(layout);
            foreach (var statue in layout)
            {
                var route = _rules.Evolutions[statue.UnitId].FirstOrDefault(x => x.Id == statue.EvolutionRouteId);
                var tier = route?.Tiers[statue.EvolutionTier - 1];
                var unit = _rules.Units[statue.UnitId];
                if (tier != null) unit = tier.Apply(unit);
                statue.HasSpawned = true;
                var pos = BattlefieldLayout.Spawn(state.Side, statue.Cell);
                var soldier = new SoldierState(_field.NextSoldierId(), state.Side, statue.Id, unit, _rules.Units[statue.UnitId], pos, unit.MaxHp, unit.Attack)
                {
                    NextAttackMs = _nowMs, Route = route, Tier = statue.EvolutionTier,
                    PassiveValue = tier?.Stat == Growth.Passive ? (int)tier.Value : 0,
                    BaseHealReadyAt = statue.UnitId == "E5" ? _nowMs + 6000 : 0,
                    TotemReadyAt = statue.UnitId == "O6" ? _nowMs + 10000 : 0
                };
                switch (statue.UnitId)
                {
                    case "H3" when route?.Id=="H3-B":
                        soldier.ChargeRange=4;
                        soldier.ChargeCooldownMs=6000;
                        if (soldier.Tier==2)
                        {
                            soldier.ChargeMultiplier=2.2;
                            soldier.ChargeSplashPercent=120;
                            soldier.ChargeRefreshOnKill=true;
                        }
                        break;
                    case "E1": soldier.PierceCount=soldier.PassiveOr(1); break;
                    case "E2": soldier.VineSlow=soldier.PassiveOr(35); break;
                    case "E3": soldier.ThornThreshold=soldier.PassiveOr(5); break;
                    case "E5": soldier.HealPercent=soldier.PassiveOr(8); break;
                    case "O1": soldier.BloodRageAttackPercent=soldier.PassiveOr(30); break;
                    case "O3": soldier.WoundDurationMs=soldier.PassiveOr(5)*1000; break;
                    case "O4": soldier.AirAttackPercent=soldier.PassiveOr(50); break;
                    case "O5":
                        soldier.ExecuteLowPercent=soldier.PassiveOr(30);
                        soldier.ExecuteCriticalPercent=soldier.PassiveExtra ?? 60;
                        break;
                    case "O6": soldier.TotemDurationMs=soldier.PassiveOr(5)*1000; break;
                }
                var effects = formation.TryGetValue(statue.Id, out var effectSet) ? effectSet : Array.Empty<string>();
                soldier.FormationIds = effects;
                soldier.Shield = effects.Contains("IronWall") ? (int)Math.Floor(unit.MaxHp * _rules.Wall + .5) : 0;
                soldier.FirstHitPending = effects.Contains("Cover");
                soldier.AttackIntervalMultiplier = effects.Contains("Volley") ? _rules.Volley : 1;
                state.Soldiers.Add(soldier.Id, soldier);
                _combatants.Add(soldier);
                state.Spawned++;
            }
        }
    }

    private IReadOnlyDictionary<long, IReadOnlyList<string>> EvaluateFormations(IReadOnlyList<StatueState> statues)
    {
        var result = new Dictionary<long, HashSet<string>>();
        foreach (var statue in statues) result[statue.Id] = new HashSet<string>();
        foreach (var column in statues.GroupBy(x => x.Cell.Col))
        {
            var rows = column.Where(x => _rules.Units[x.UnitId].Range == RangeClass.Melee).Select(x => x.Cell.Row).ToHashSet();
            foreach (var statue in column.Where(x => Enumerable.Range(x.Cell.Row - 2, 3).Any(start => start >= 1 && rows.Contains(start) && rows.Contains(start + 1) && rows.Contains(start + 2)))) result[statue.Id].Add("IronWall");
            rows = column.Where(x => _rules.Units[x.UnitId].Range == RangeClass.Ranged).Select(x => x.Cell.Row).ToHashSet();
            foreach (var statue in column.Where(x => Enumerable.Range(x.Cell.Row - 2, 3).Any(start => start >= 1 && rows.Contains(start) && rows.Contains(start + 1) && rows.Contains(start + 2)))) result[statue.Id].Add("Volley");
        }
        foreach (var statue in statues)
        {
            var unit = _rules.Units[statue.UnitId];
            if (unit.Range == RangeClass.Ranged && statues.Any(x => x.Cell.Row == statue.Cell.Row && x.Cell.Col == statue.Cell.Col + 1 && _rules.Units[x.UnitId].Range == RangeClass.Melee)) result[statue.Id].Add("Cover");
        }
        return result.ToDictionary(x => x.Key, x => (IReadOnlyList<string>)x.Value.ToArray());
    }
    public IReadOnlyDictionary<Cell,IReadOnlyList<string>> Preview(Side side, string? unit=null, Cell? cell=null, long moving=0)
    {
        var layout = _sides[side].Statues.Values.Where(x=>x.Id!=moving).ToList();
        if (unit!=null && cell.HasValue && IsValidCell(cell.Value) && !layout.Any(x=>x.Cell.Equals(cell.Value)))
            layout.Add(new StatueState(0,side,unit,cell.Value));
        var effects = EvaluateFormations(layout);
        return layout.ToDictionary(x=>x.Cell,x=>effects[x.Id]);
    }

    private void Finish(OutcomeKind kind, Side? winner)
    {
        if (_finished) return;
        if (kind!=OutcomeKind.Deadline)
        {
            if (UntilBoundary==0) PostRoundIncome();
            CloseRound();
        }
        _finished = true;
        Phase = Phase.Finished;
        Outcome = new Outcome(kind, winner);
        Report = BuildFinalReport(Outcome.Value);
        FinalReportCount++;
    }

    private FinalReport BuildFinalReport(Outcome outcome)
    {
        var reports = _sides.Values.OrderBy(x => x.Side).Select(state => new SideReport(
            state.Side,
            state.Hp,
            state.Gold,
            state.Statues.Count,
            state.Spawned,
            _combatEvents.Count(x => !x.Breach && x.AttackerSide == state.Side),
            _combatEvents.Count(x => x.Breach && x.Side == state.Side),
            RuleConfig.InitialHp - state.Hp)).ToArray();
        var ledger = _sides.Values.SelectMany(x => x.Ledger).ToArray();
        var heroes = _combatants
            .GroupBy(x => (x.Side, x.Definition.Id, x.BaseDefinition.Name, x.BaseDefinition.Kingdom, x.BaseDefinition.Role, x.BaseDefinition.Cost))
            .Select(group => new HeroCombatReport(
                group.Key.Side,
                group.Key.Id,
                group.Key.Name,
                group.Key.Kingdom,
                group.Key.Role,
                group.Key.Cost,
                group.Count(),
                group.Sum(x => x.DamageDone),
                group.Sum(x => x.HealingDone),
                group.Sum(x => x.DamageTaken),
                group.Sum(x => x.ShieldedDamage),
                group.Sum(x => x.BuffApplications),
                group.Sum(x => x.BuffScore),
                group.Sum(x => x.Kills),
                group.Sum(x => x.Deaths),
                group.Sum(x => x.Breaches)))
            .OrderByDescending(x => x.ImpactPerUnit)
            .ThenBy(x => x.Side)
            .ThenBy(x => x.Name)
            .ToArray();
        return new FinalReport(_nowMs, Wave, outcome, reports, ledger, _combatEvents.ToArray(), heroes);
    }
    private bool CanAcceptBuild(out string error) { if (Phase is Phase.Preparation or Phase.Battle && Wave < RuleConfig.MaxRounds) { error = string.Empty; return true; } error = "当前阶段不可建造"; return false; }
    private bool IsValidCell(Cell cell) => cell.Row is >= 1 and <= RuleConfig.GridRows && cell.Col is >= 1 and <= RuleConfig.GridColumns;
    private bool TryFindStatue(Side side, long id, out StatueState statue, out Cell source, out string error)
    { foreach (var item in _sides[side].Statues) if (item.Value.Id == id) { statue = item.Value; source = item.Key; error = string.Empty; return true; } statue = null!; source = default; error = "石像不存在"; return false; }
    private bool TrySpend(SideState state, LedgerKind kind, int amount, out string error)
    {
        if (state.Gold < amount) { error = $"金币不足，差额 {amount - state.Gold}"; return false; }
        state.Gold -= amount;
        state.Ledger.Add(new LedgerEntry(state.Side, kind, amount, amount, 0, state.Gold));
        error = string.Empty; return true;
    }

    private bool TryPost(SideState state, LedgerKind kind, int amount, out string error)
    {
        var applied = Math.Min(amount, RuleConfig.GoldCap - state.Gold);
        var overflow = amount - applied;
        state.Gold += applied;
        state.Ledger.Add(new LedgerEntry(state.Side, kind, amount, applied, overflow, state.Gold));
        error = string.Empty; return true;
    }

    private void PostRoundIncome()
    {
        var reward = Economy.RoundReward(_rules.BaseGold, Wave);
        foreach (var state in _sides.Values)
        {
            TryPost(state, LedgerKind.RoundReward, reward, out _);
            var opponent = state.Side == Side.Player ? Side.Computer : Side.Player;
            var bonus = Economy.ComebackRoundBonus(reward, state.Hp, _sides[opponent].Hp);
            if (bonus > 0) TryPost(state, LedgerKind.ComebackBonus, bonus, out _);
        }
    }

    public void SetSoldierPositionForTest(Side side, long soldierId, Vec2 position)
    {
        if (_sides[side].Soldiers.TryGetValue(soldierId, out var soldier)) soldier.Position = position;
    }

    public void SetSideHpForTest(Side side, int hp) => _sides[side].Hp = Math.Clamp(hp, 0, RuleConfig.InitialHp);

    private void ResolveKill(Side side, SoldierState target)
    {
        SoldierKilled?.Invoke(_nowMs,target);
        if (target.King!=null) return;
        target.Deaths++;
        var killer = target.LastAttacker;
        if (killer != null) killer.Kills++;
        _combatEvents.Add(new CombatEvent(_nowMs,side,target.Id,target.Definition.Id,target.Definition.Cost,false,side));
        var opponent = side == Side.Player ? Side.Computer : Side.Player;
        var comeback = _sides[side].Hp < _sides[opponent].Hp;
        TryPost(_sides[side],LedgerKind.KillReward,Economy.KillReward(target.Definition.Cost, comeback),out _);
    }

    private void ResolveBreach(Side side, SoldierState soldier)
    {
        soldier.Breaches++;
        var state = _sides[side];
        if (!state.Soldiers.Remove(soldier.Id)) return;
        var victim = side == Side.Player ? Side.Computer : Side.Player;
        if (side == Side.Player) RecordBreach(soldier);
        var damage = Economy.BreachDamage(soldier.Definition.Id);
        _sides[victim].Hp = Math.Max(0, _sides[victim].Hp - damage);
        _combatEvents.Add(new CombatEvent(_nowMs, side, soldier.Id, soldier.Definition.Id, soldier.Definition.Cost, true, null));
        TryPost(state, LedgerKind.BreachReward, Economy.BreachReward(soldier.Definition.Cost), out _);
    }

    private void CheckEliminationOutcome()
    {
        var playerDead = _sides[Side.Player].Hp == 0;
        var computerDead = _sides[Side.Computer].Hp == 0;
        if (!playerDead && !computerDead) return;
        if (playerDead && computerDead) Finish(OutcomeKind.Draw, null);
        else Finish(OutcomeKind.Elimination, playerDead ? Side.Computer : Side.Player);
    }


}

public static class DeckDrawer
{
    public static string[] Draw(RuleConfig rules, Random random)
    {
        var melee = rules.Units.Values.Where(x => x.Range == RangeClass.Melee).OrderBy(_ => random.Next()).ToArray();
        var ranged = rules.Units.Values.Where(x => x.Range == RangeClass.Ranged).OrderBy(_ => random.Next()).ToArray();
        var meleeCount = random.Next(2) == 0 ? 3 : 4;
        return melee.Take(meleeCount).Concat(ranged.Take(7 - meleeCount)).Select(x => x.Id).ToArray();
    }

    private static readonly string[][] Plans =
    {
        new[] { "H1", "H4", "H2", "H6" },
        new[] { "E2", "H5", "E3", "E4" },
        new[] { "O1", "O3", "O2", "O6" },
        new[] { "H1", "E5", "H2", "E6" },
        new[] { "O7", "E7", "H7", "E2" }
    };

    public static string[] DrawNormal(RuleConfig rules, Random random) =>
        Complete(rules, random, Plans[random.Next(Plans.Length)].ToList());

    public static string[] DrawHard(RuleConfig rules, IReadOnlyList<string> opponentDeck, Random? random = null)
    {
        random ??= new Random();
        var enemies = opponentDeck.Select(id => rules.Units[id]).ToArray();
        var melee = new[] { "H1", "H2", "H3", "E2", "E3", "O2", "O1" };
        var ranged = new[] { "H4", "H5", "E1", "E5", "O4", "O5", "O6" };
        var front = melee[random.Next(melee.Length)];
        var back = enemies.Count(x => x.Flying) >= 2 ? "O4" : ranged[random.Next(ranged.Length)];
        if (enemies.Any(x => x.Id == "H2") && back != "O4" && random.Next(2) == 0)
        {
            front = new[] { "E3", "O2", "H3" }[random.Next(3)];
            back = "E5";
        }
        var hand = new List<string> { front, back };
        void Add(string id)
        {
            if (hand.Count < 7 && !hand.Contains(id) &&
                hand.Count(x => rules.Units[x].Range == rules.Units[id].Range) < 4)
                hand.Add(id);
        }
        if (back == "E5" && enemies.Any(x => x.Id == "H2")) Add("H2");
        if (rules.Units[front].MaxHp < 400) Add(new[] { "H2", "E3", "O2" }[random.Next(3)]);
        if (rules.Units[front].Cost > 130) Add(random.Next(2) == 0 ? "E2" : "H1");
        if (enemies.Any(x => x.Flying)) Add("O4");
        if (enemies.Count(x => x.ArmorType == ArmorType.Heavy) >= 2)
            Add(random.Next(2) == 0 ? "H5" : "E5");
        if (enemies.Any(x => x.Id is "E5" or "E4")) Add(random.Next(2) == 0 ? "O5" : "H4");
        if (enemies.Count(x => x.MaxHp >= 400) >= 2) Add(back == "E5" ? "H4" : "O3");
        return Complete(rules, random, hand);
    }

    private static string[] Complete(RuleConfig rules, Random random, List<string> hand)
    {
        foreach (var unit in rules.Units.Values.OrderBy(_ => random.Next()))
        {
            if (hand.Count == 7) break;
            if (!hand.Contains(unit.Id) && hand.Count(x => rules.Units[x].Range == unit.Range) < 4)
                hand.Add(unit.Id);
        }
        return hand.ToArray();
    }
}
}
