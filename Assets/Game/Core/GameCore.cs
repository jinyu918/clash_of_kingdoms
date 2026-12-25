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
public enum LedgerKind { Build, Upgrade, Spell, SellRefund, RoundReward, KillReward, BreachReward }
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
public sealed record FinalReport(long DurationMs, int Wave, Outcome Outcome, IReadOnlyList<SideReport> Sides, IReadOnlyList<LedgerEntry> Ledger, IReadOnlyList<CombatEvent> Events);
public sealed record UserSettings(double Volume, bool Fullscreen, bool ShowDamage, bool ScreenShake, int Width, int Height)
{
    public static UserSettings Default => new(.8, true, true, false, 1920, 1080);
    public bool Validate(out string error)
    {
        if (double.IsNaN(Volume) || Volume < 0 || Volume > 1) { error = "音量必须在 0 到 1 之间"; return false; }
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
            if (parts.Length != 6) return UserSettings.Default;
            var value = new UserSettings(double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture),
                bool.Parse(parts[1]), bool.Parse(parts[2]), bool.Parse(parts[3]), int.Parse(parts[4]), int.Parse(parts[5]));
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
            File.WriteAllText(_path, string.Join("|", value.Volume.ToString(System.Globalization.CultureInfo.InvariantCulture), value.Fullscreen, value.ShowDamage, value.ScreenShake, value.Width, value.Height));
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
    public static int KillReward(int cost) => (cost + 49) / 50;
    public static int BreachReward(int cost) => KillReward(cost) * 2;
    public static int BreachDamage(int cost) => cost < 150 ? 1 : cost < 400 ? 2 : 3;
}

public static class Combat
{
    public static HitResult ResolveHit(int attack, AttackType attackType, ArmorType armorType, int armor, RuleConfig rules, double skillMultiplier = 1, double firstHitMultiplier = 1)
    {
        var effectiveArmor = Math.Max(0, armor);
        var counter = rules.Counters[attackType][armorType];
        var raw = attack * counter * 100d / (100 + effectiveArmor) * skillMultiplier * firstHitMultiplier;
        var damage = raw <= 0 ? 0 : Math.Max(1, (int)Math.Floor(raw + .5));
        return new HitResult(damage, 0, damage, false);
    }
}

public sealed record LedgerEntry(Side Side, LedgerKind Kind, int Requested, int Applied, int Overflow, int Balance);
public sealed class SideState
{
    public Side Side { get; }
    public int Hp { get; set; } = RuleConfig.InitialHp;
    public int Gold { get; set; }
    public IReadOnlyList<string> Deck { get; internal set; } = Array.Empty<string>();
    public Dictionary<Cell, StatueState> Statues { get; } = new();
    public Dictionary<long, SoldierState> Soldiers { get; } = new();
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
public sealed class SoldierState
{
    public long Id { get; }
    public Side Side { get; }
    public long StatueId { get; }
    public UnitDefinition Definition { get; }
    public Vec2 Position { get; set; }
    public int Hp { get; set; }
    public int Shield { get; set; }
    public EvolutionRoute? Route { get; internal set; }
    public int Tier { get; internal set; }
    public int PassiveValue { get; internal set; }
    public int PassiveOr(int defaultValue) => PassiveValue > 0 ? PassiveValue : defaultValue;
    public bool FirstHitPending { get; set; }
    public double AttackIntervalMultiplier { get; set; } = 1;
    public IReadOnlyList<string> FormationIds { get; internal set; } = Array.Empty<string>();
    public long ChargeUntilMs { get; internal set; }
    public long HoldUntilMs { get; internal set; }
    public int MaxHp { get; }
    public int Attack { get; }
    public long NextAttackMs { get; set; }
    public bool Alive => Hp > 0;
    public SoldierState(long id, Side side, long statueId, UnitDefinition definition, Vec2 position, int maxHp, int attack) { Id = id; Side = side; StatueId = statueId; Definition = definition; Position = position; MaxHp = maxHp; Attack = attack; Hp = maxHp; }
}

public sealed class GameController
{
    private readonly RuleConfig _rules;
    private readonly Random _random;
    private readonly Dictionary<Side, SideState> _sides;
    private long _nextStatueId = 1;
    private long _nextSoldierId = 1;
    private long _nowMs;
    private bool _finished;
    private readonly List<CombatEvent> _combatEvents = new();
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
    public GameController(RuleConfig rules, Random? random = null) { _rules = rules; _random = random ?? new Random(); _sides = new Dictionary<Side, SideState> { [Side.Player] = new(Side.Player, 0), [Side.Computer] = new(Side.Computer, 0) }; }
    public SideState GetSide(Side side) => _sides[side];
    public void SetDeckForTest(Side side, IReadOnlyList<string> deck) => _sides[side].Deck = deck.ToArray();
    public bool ConfirmDeck(IReadOnlyList<string> playerDeck, Difficulty difficulty, out string error)
    {
        if (!DeckValidator.Validate(_rules, playerDeck, out error)) return false;
        var computerDeck = DeckDrawer.Draw(_rules, _random);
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
        if (!CanAcceptBuild(out error)) return false;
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
        if (_nowMs < _strategyReadyAt[side]) { error = "策略冷却中"; return false; }
        var soldiers = _sides[side].Soldiers.Values.Where(x => x.Alive && IsOwnBattlefield(side, x.Position)).ToArray();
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

    public bool ComputerAct(Difficulty difficulty, out string error)
    {
        var state = _sides[Side.Computer];
        var cells = Enumerable.Range(1, RuleConfig.GridRows).SelectMany(row => Enumerable.Range(1, RuleConfig.GridColumns).Select(col => new Cell(row, col))).Where(cell => !state.Statues.ContainsKey(cell)).ToArray();
        var choices = state.Deck.Where(id => _rules.Units[id].Cost <= state.Gold).ToArray();
        if (choices.Length == 0 || cells.Length == 0) { error = "电脑没有合法建造项"; return false; }
        string unitId;
        if (difficulty == Difficulty.Easy) unitId = choices[_random.Next(choices.Length)];
        else if (difficulty == Difficulty.Normal)
        {
            var meleeCount = state.Statues.Values.Count(x => _rules.Units[x.UnitId].Range == RangeClass.Melee);
            unitId = choices.OrderBy(id => _rules.Units[id].Range == (meleeCount > state.Statues.Count / 2 ? RangeClass.Ranged : RangeClass.Melee) ? 0 : 1).ThenBy(id => _rules.Units[id].Cost).First();
        }
        else
        {
            var enemyUnits = _sides[Side.Player].Soldiers.Values.Select(x => x.Definition).ToArray();
            unitId = choices.OrderByDescending(id => enemyUnits.Length == 0 ? 0 : enemyUnits.Average(enemy => _rules.Counters[_rules.Units[id].AttackType][enemy.ArmorType])).ThenBy(id => _rules.Units[id].Cost).First();
        }
        return Build(Side.Computer, unitId, cells[0], out error);
    }

    public IReadOnlyDictionary<string, IReadOnlyList<string>> GetFormationPreview(Side side, IReadOnlyList<(string unitId, Cell cell)> layout)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var item in layout)
        {
            var covered = layout.Where(x => x.cell.Row == item.cell.Row && x.cell.Col == item.cell.Col + 1 && _rules.Units[x.unitId].Range == RangeClass.Melee && _rules.Units[item.unitId].Range == RangeClass.Ranged).Select(x => "Cover").ToArray();
            if (covered.Length > 0) result[item.unitId] = covered;
        }
        return result;
    }
    public void Advance(long deltaMs)
    {
        if (deltaMs < 0 || _finished || Phase is not (Phase.Preparation or Phase.Battle)) return;
        var target = _nowMs + deltaMs;
        while (_nowMs < target && !_finished)
        {
            var nextBoundary = Wave == 0 ? RuleConfig.PreparationMs : RuleConfig.PreparationMs + RuleConfig.RoundMs * Wave;
            var boundaryStep = Math.Min(target, nextBoundary);
            var combatTarget = Math.Min(boundaryStep, _nowMs + 50);
            SimulateCombat(combatTarget - _nowMs);
            _nowMs = combatTarget;
            if (_nowMs == nextBoundary) CompleteBoundary();
        }
        StateChanged?.Invoke();
    }
    private void CompleteBoundary()
    {
        if (Wave > 0) foreach (var state in _sides.Values) TryPost(state, LedgerKind.RoundReward, Economy.RoundReward(_rules.BaseGold, Wave), out _);
        if (Wave >= RuleConfig.MaxRounds) { var hp = GetSide(Side.Player).Hp.CompareTo(GetSide(Side.Computer).Hp);
            Finish(OutcomeKind.Deadline, hp == 0 ? (Side?)null : hp > 0 ? Side.Player : Side.Computer); return; }
        Wave++; Phase = Phase.Battle; SpawnWave();
    }
    private void SpawnWave()
    {
        foreach (var state in _sides.Values)
        {
            var layout = state.Statues.Values.ToArray();
            var formation = EvaluateFormations(layout);
            foreach (var statue in layout)
            {
                var route = _rules.Evolutions[statue.UnitId].FirstOrDefault(x => x.Id == statue.EvolutionRouteId);
                var tier = route?.Tiers[statue.EvolutionTier - 1];
                var unit = _rules.Units[statue.UnitId];
                if (tier != null) unit = tier.Apply(unit);
                statue.HasSpawned = true;
                var pos = PositionFor(state.Side, statue.Cell);
                var soldier = new SoldierState(_nextSoldierId++, state.Side, statue.Id, unit, pos, unit.MaxHp, unit.Attack)
                {
                    NextAttackMs = _nowMs, Route = route, Tier = statue.EvolutionTier,
                    PassiveValue = tier?.Stat == Growth.Passive ? (int)tier.Value : 0
                };
                var effects = formation.TryGetValue(statue.Id, out var effectSet) ? effectSet : Array.Empty<string>();
                soldier.FormationIds = effects;
                soldier.Shield = effects.Contains("IronWall") ? (int)Math.Floor(unit.MaxHp * _rules.Wall + .5) : 0;
                soldier.FirstHitPending = effects.Contains("Cover");
                soldier.AttackIntervalMultiplier = effects.Contains("Volley") ? _rules.Volley : 1;
                state.Soldiers.Add(soldier.Id, soldier);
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
    private void Finish(OutcomeKind kind, Side? winner)
    {
        if (_finished) return;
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
            _combatEvents.Count(x => x.Side == state.Side) + state.Soldiers.Count,
            _combatEvents.Count(x => !x.Breach && x.AttackerSide == state.Side),
            _combatEvents.Count(x => x.Breach && x.Side == state.Side),
            RuleConfig.InitialHp - state.Hp)).ToArray();
        var ledger = _sides.Values.SelectMany(x => x.Ledger).ToArray();
        return new FinalReport(_nowMs, Wave, outcome, reports, ledger, _combatEvents.ToArray());
    }
    private Vec2 PositionFor(Side side, Cell cell) => new(side == Side.Player ? cell.Col - .5 : 24 - cell.Col + .5, 6.5 - cell.Row);
    private bool CanAcceptBuild(out string error) { if (Phase is Phase.Preparation or Phase.Battle && Wave < RuleConfig.MaxRounds) { error = string.Empty; return true; } error = "当前阶段不可建造"; return false; }
    private bool IsValidCell(Cell cell) => cell.Row is >= 1 and <= RuleConfig.GridRows && cell.Col is >= 1 and <= RuleConfig.GridColumns;
    private bool IsOwnBattlefield(Side side, Vec2 position) => side == Side.Player ? position.X < 8 : position.X >= 16;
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

    public void SetSoldierPositionForTest(Side side, long soldierId, Vec2 position)
    {
        if (_sides[side].Soldiers.TryGetValue(soldierId, out var soldier)) soldier.Position = position;
    }

    public void SetSideHpForTest(Side side, int hp) => _sides[side].Hp = Math.Clamp(hp, 0, RuleConfig.InitialHp);

    private void SimulateCombat(long deltaMs)
    {
        if (deltaMs <= 0 || Wave == 0) return;
        var seconds = deltaMs / 1000d;
        var breaches = new List<(Side side, SoldierState soldier)>();
        foreach (var state in _sides.Values)
        {
            foreach (var soldier in state.Soldiers.Values.ToArray())
            {
                if (!soldier.Alive) continue;
                var enemy = FindTarget(soldier);
                if (enemy != null && soldier.Position.DistanceSquared(enemy.Position) <= soldier.Definition.Reach * soldier.Definition.Reach)
                {
                    if (_nowMs + deltaMs >= soldier.NextAttackMs)
                    {
                        ResolveAttack(soldier, enemy);
                        soldier.NextAttackMs = _nowMs + (long)Math.Ceiling(1000d / soldier.Definition.AttacksPerSecond * soldier.AttackIntervalMultiplier);
                    }
                }
                else
                {
                    var direction = soldier.Side == Side.Player ? 1 : -1;
                    var speedMultiplier = soldier.HoldUntilMs > _nowMs ? 0 : soldier.ChargeUntilMs > _nowMs ? 2 : 1;
                    soldier.Position = new Vec2(soldier.Position.X + direction * soldier.Definition.Speed * speedMultiplier * seconds, soldier.Position.Y);
                    if ((soldier.Side == Side.Player && soldier.Position.X >= 16) || (soldier.Side == Side.Computer && soldier.Position.X <= 8)) breaches.Add((soldier.Side, soldier));
                }
            }
        }
        foreach (var item in breaches.GroupBy(x => x.soldier.Id).Select(x => x.First()).ToArray()) ResolveBreach(item.side, item.soldier);
        CheckEliminationOutcome();
        RemoveDeadSoldiers();
    }

    private SoldierState? FindTarget(SoldierState soldier)
    {
        var enemySide = soldier.Side == Side.Player ? Side.Computer : Side.Player;
        return _sides[enemySide].Soldiers.Values.Where(x => x.Alive).OrderBy(x => soldier.Position.DistanceSquared(x.Position)).ThenBy(x => x.Id).FirstOrDefault();
    }

    private void ResolveAttack(SoldierState attacker, SoldierState target)
    {
        var firstHitMultiplier = attacker.FirstHitPending ? _rules.Cover : 1;
        var hit = Combat.ResolveHit(attacker.Attack, attacker.Definition.AttackType, target.Definition.ArmorType, target.Definition.Armor, _rules, 1, firstHitMultiplier);
        attacker.FirstHitPending = false;
        var shieldLoss = Math.Min(attacker.Shield, hit.Damage);
        var targetDamage = hit.Damage;
        var targetShieldLoss = Math.Min(target.Shield, targetDamage);
        target.Shield -= targetShieldLoss;
        target.Hp = Math.Max(0, target.Hp - (targetDamage - targetShieldLoss));
        if (target.Hp == 0) {
            _combatEvents.Add(new CombatEvent(_nowMs, attacker.Side, target.Id, target.Definition.Id, target.Definition.Cost, false, attacker.Side));
            TryPost(_sides[attacker.Side], LedgerKind.KillReward, Economy.KillReward(target.Definition.Cost), out _);
        }
    }

    private void ResolveBreach(Side side, SoldierState soldier)
    {
        var state = _sides[side];
        if (!state.Soldiers.Remove(soldier.Id)) return;
        var victim = side == Side.Player ? Side.Computer : Side.Player;
        var damage = Economy.BreachDamage(soldier.Definition.Cost);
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

    private void RemoveDeadSoldiers()
    {
        foreach (var state in _sides.Values)
            foreach (var soldier in state.Soldiers.Values.Where(x => !x.Alive).ToArray()) state.Soldiers.Remove(soldier.Id);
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
}

}
