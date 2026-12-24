using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ClashOfKingdoms
{

public enum Side { Player, Computer }
public enum Difficulty { Easy, Normal, Hard }
public enum RangeClass { Melee, Ranged }
public enum AttackType { Normal, Pierce, Magic }
public enum ArmorType { Light, Medium, Heavy }
public enum Phase { DeckSelection, Preparation, Battle, Finished }
public enum LedgerKind { Build, SellRefund, RoundReward, KillReward, BreachReward }

public readonly record struct Cell(int Row, int Col);
public readonly record struct Vec2(double X, double Y)
{
    public double DistanceSquared(Vec2 other) { var dx = X - other.X; var dy = Y - other.Y; return dx * dx + dy * dy; }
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
    int Armor);

public sealed class RuleConfig
{
    public const int GridRows = 6;
    public const int GridColumns = 8;
    public const int MaxRounds = 50;
    public const long PreparationMs = 35_000;
    public const long RoundMs = 27_000;
    public const int InitialHp = 100;
    public const int GoldCap = 9_999;
    public const double StrategyCooldownSeconds = 45.9;
    public int BaseGold { get; init; } = 100;
    public IReadOnlyDictionary<string, UnitDefinition> Units { get; init; } = new ReadOnlyDictionary<string, UnitDefinition>(new Dictionary<string, UnitDefinition>());
    public IReadOnlyDictionary<AttackType, IReadOnlyDictionary<ArmorType, double>> Counters { get; init; } = DefaultCounters();

    public bool Validate(out IReadOnlyList<string> issues)
    {
        var errors = new List<string>();
        if (Units.Count != 21) errors.Add($"Expected 21 units, got {Units.Count}");
        if (Units.Values.Count(x => x.Range == RangeClass.Melee) != 10) errors.Add("Expected 10 melee units");
        if (Units.Values.Count(x => x.Range == RangeClass.Ranged) != 11) errors.Add("Expected 11 ranged units");
        if (Units.Values.Any(x => x.Cost <= 0 || x.MaxHp <= 0 || x.AttacksPerSecond <= 0 || x.Speed <= 0 || x.Reach <= 0)) errors.Add("Unit positive-value validation failed");
        if (Units.Values.Select(x => x.Speed).Distinct().Count() != 1) errors.Add("Base movement speed must be shared");
        if (BaseGold <= 0) errors.Add("BaseGold must be positive");
        foreach (var attack in Enum.GetValues<AttackType>())
            foreach (var armor in Enum.GetValues<ArmorType>())
                if (!Counters.TryGetValue(attack, out var row) || !row.ContainsKey(armor)) errors.Add($"Missing counter {attack}/{armor}");
        issues = errors;
        return errors.Count == 0;
    }

    public static RuleConfig CreateDefault()
    {
        var rows = new[]
        {
            U("H1","剑士","人类",RangeClass.Melee,60,145,17,1.00,1.0,1.0,AttackType.Normal,ArmorType.Medium,10),
            U("H2","盾卫","人类",RangeClass.Melee,100,275,14,0.80,1.0,1.0,AttackType.Normal,ArmorType.Heavy,30),
            U("H3","骑士","人类",RangeClass.Melee,120,300,28,0.85,1.0,1.1,AttackType.Normal,ArmorType.Heavy,25),
            U("H4","弓箭手","人类",RangeClass.Ranged,80,90,19,1.00,1.0,4.5,AttackType.Pierce,ArmorType.Light,5),
            U("H5","法师","人类",RangeClass.Ranged,150,105,42,0.65,1.0,4.0,AttackType.Magic,ArmorType.Light,5),
            U("H6","火枪手","人类",RangeClass.Ranged,200,155,68,0.60,1.0,5.5,AttackType.Pierce,ArmorType.Medium,15),
            U("H7","狮鹫骑手","人类",RangeClass.Ranged,400,470,86,0.80,1.0,3.5,AttackType.Magic,ArmorType.Heavy,25),
            U("E1","双刃游侠","精灵",RangeClass.Melee,70,120,13,1.60,1.0,1.0,AttackType.Normal,ArmorType.Light,5),
            U("E2","棘矛卫","精灵",RangeClass.Melee,110,225,27,1.00,1.0,1.7,AttackType.Pierce,ArmorType.Medium,15),
            U("E3","古树卫士","精灵",RangeClass.Melee,260,660,42,0.60,1.0,1.2,AttackType.Normal,ArmorType.Heavy,40),
            U("E4","林地射手","精灵",RangeClass.Ranged,90,80,17,1.30,1.0,4.8,AttackType.Pierce,ArmorType.Light,5),
            U("E5","月井祭司","精灵",RangeClass.Ranged,140,125,21,0.85,1.0,4.0,AttackType.Magic,ArmorType.Medium,10),
            U("E6","星辉术士","精灵",RangeClass.Ranged,220,140,65,0.75,1.0,5.0,AttackType.Magic,ArmorType.Light,5),
            U("E7","风翼龙","精灵",RangeClass.Ranged,300,310,52,1.00,1.0,4.0,AttackType.Pierce,ArmorType.Medium,20),
            U("O1","斧兵","兽族",RangeClass.Melee,50,125,20,0.85,1.0,1.0,AttackType.Normal,ArmorType.Light,0),
            U("O2","狼骑兵","兽族",RangeClass.Melee,100,190,26,1.10,1.0,1.2,AttackType.Pierce,ArmorType.Medium,10),
            U("O3","狂战士","兽族",RangeClass.Melee,160,310,36,1.05,1.0,1.0,AttackType.Normal,ArmorType.Medium,15),
            U("O4","山岭巨兽","兽族",RangeClass.Melee,420,960,95,0.60,1.0,1.4,AttackType.Normal,ArmorType.Heavy,40),
            U("O5","猎矛手","兽族",RangeClass.Ranged,80,105,26,0.80,1.0,3.8,AttackType.Pierce,ArmorType.Light,5),
            U("O6","巫医","兽族",RangeClass.Ranged,150,145,32,0.80,1.0,4.0,AttackType.Magic,ArmorType.Medium,10),
            U("O7","双足飞龙","兽族",RangeClass.Ranged,280,325,58,0.75,1.0,3.8,AttackType.Magic,ArmorType.Light,10)
        };
        return new RuleConfig { Units = new ReadOnlyDictionary<string, UnitDefinition>(rows.ToDictionary(x => x.Id)) };
    }

    private static UnitDefinition U(string id, string name, string kingdom, RangeClass range, int cost, int hp, int attack, double aps, double speed, double reach, AttackType attackType, ArmorType armorType, int armor) => new(id, name, kingdom, range, cost, hp, attack, aps, speed, reach, attackType, armorType, armor);
    private static IReadOnlyDictionary<AttackType, IReadOnlyDictionary<ArmorType, double>> DefaultCounters() => new ReadOnlyDictionary<AttackType, IReadOnlyDictionary<ArmorType, double>>(new Dictionary<AttackType, IReadOnlyDictionary<ArmorType, double>>
    {
        [AttackType.Normal] = new ReadOnlyDictionary<ArmorType, double>(new Dictionary<ArmorType, double> { [ArmorType.Light] = .8, [ArmorType.Medium] = 1.3, [ArmorType.Heavy] = .9 }),
        [AttackType.Pierce] = new ReadOnlyDictionary<ArmorType, double>(new Dictionary<ArmorType, double> { [ArmorType.Light] = 1.3, [ArmorType.Medium] = 1.0, [ArmorType.Heavy] = .8 }),
        [AttackType.Magic] = new ReadOnlyDictionary<ArmorType, double>(new Dictionary<ArmorType, double> { [ArmorType.Light] = 1.1, [ArmorType.Medium] = .7, [ArmorType.Heavy] = 1.3 })
    });
}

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

public sealed record LedgerEntry(Side Side, LedgerKind Kind, int Requested, int Applied, int Overflow, int Balance);
public sealed class SideState
{
    public Side Side { get; }
    public int Hp { get; set; } = RuleConfig.InitialHp;
    public int Gold { get; set; }
    public IReadOnlyList<string> Deck { get; internal set; } = Array.Empty<string>();
    public Dictionary<Cell, StatueState> Statues { get; } = new();
    public Dictionary<long, SoldierState> Soldiers { get; } = new();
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
    public bool Alive => Hp > 0;
    public SoldierState(long id, Side side, long statueId, UnitDefinition definition, Vec2 position) { Id = id; Side = side; StatueId = statueId; Definition = definition; Position = position; Hp = definition.MaxHp; }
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
    public Phase Phase { get; private set; } = Phase.DeckSelection;
    public int Wave { get; private set; }
    public long NowMs => _nowMs;
    public IReadOnlyDictionary<Side, SideState> Sides => _sides;
    public event Action? StateChanged;
    public GameController(RuleConfig rules, Random? random = null) { _rules = rules; _random = random ?? new Random(); _sides = new Dictionary<Side, SideState> { [Side.Player] = new(Side.Player, 0), [Side.Computer] = new(Side.Computer, 0) }; }
    public SideState GetSide(Side side) => _sides[side];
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
        if (!TryPost(state, LedgerKind.Build, unit.Cost, out error)) return false;
        var statue = new StatueState(_nextStatueId++, side, unitId, cell); state.Statues.Add(cell, statue); error = string.Empty; StateChanged?.Invoke(); return true;
    }
    public bool Move(Side side, long statueId, Cell target, out string error)
    {
        if (!TryFindStatue(side, statueId, out var statue, out var source, out error)) return false;
        if (statue.HasSpawned) { error = "首产后不能移动"; return false; }
        if (!IsValidCell(target)) { error = "格位越界"; return false; }
        if (_sides[side].Statues.ContainsKey(target)) { error = "格位已占用"; return false; }
        _sides[side].Statues.Remove(source); statue.Cell = target; _sides[side].Statues.Add(target, statue); error = string.Empty; StateChanged?.Invoke(); return true;
    }
    public bool Sell(Side side, long statueId, long quoteVersion, out string error)
    {
        if (!TryFindStatue(side, statueId, out var statue, out var source, out error)) return false;
        if (statue.QuoteVersion != quoteVersion) { error = "报价已过期"; return false; }
        var cost = _rules.Units[statue.UnitId].Cost;
        var refund = statue.HasSpawned ? cost / 2 : cost;
        _sides[side].Statues.Remove(source); TryPost(_sides[side], LedgerKind.SellRefund, -refund, out error); StateChanged?.Invoke(); return true;
    }
    public void Advance(long deltaMs)
    {
        if (deltaMs < 0 || _finished || Phase is not (Phase.Preparation or Phase.Battle)) return;
        var target = _nowMs + deltaMs;
        while (_nowMs < target && !_finished)
        {
            var nextBoundary = Wave == 0 ? RuleConfig.PreparationMs : RuleConfig.PreparationMs + RuleConfig.RoundMs * Wave;
            var step = Math.Min(target, nextBoundary);
            _nowMs = step;
            if (_nowMs == nextBoundary) { CompleteBoundary(); }
        }
        StateChanged?.Invoke();
    }
    private void CompleteBoundary()
    {
        if (Wave > 0) foreach (var state in _sides.Values) TryPost(state, LedgerKind.RoundReward, Economy.RoundReward(_rules.BaseGold, Wave), out _);
        if (Wave >= RuleConfig.MaxRounds) { Finish(); return; }
        Wave++; Phase = Phase.Battle; SpawnWave();
    }
    private void SpawnWave()
    {
        foreach (var state in _sides.Values)
        {
            foreach (var statue in state.Statues.Values.ToArray())
            {
                var unit = _rules.Units[statue.UnitId];
                statue.HasSpawned = true;
                var pos = PositionFor(state.Side, statue.Cell);
                var soldier = new SoldierState(_nextSoldierId++, state.Side, statue.Id, unit, pos);
                state.Soldiers.Add(soldier.Id, soldier);
            }
        }
    }
    private void Finish() { _finished = true; Phase = Phase.Finished; }
    private Vec2 PositionFor(Side side, Cell cell) => new(side == Side.Player ? cell.Col - .5 : 24 - cell.Col + .5, 6.5 - cell.Row);
    private bool CanAcceptBuild(out string error) { if (Phase is Phase.Preparation or Phase.Battle && Wave < RuleConfig.MaxRounds) { error = string.Empty; return true; } error = "当前阶段不可建造"; return false; }
    private bool IsValidCell(Cell cell) => cell.Row is >= 1 and <= RuleConfig.GridRows && cell.Col is >= 1 and <= RuleConfig.GridColumns;
    private bool TryFindStatue(Side side, long id, out StatueState statue, out Cell source, out string error)
    { foreach (var item in _sides[side].Statues) if (item.Value.Id == id) { statue = item.Value; source = item.Key; error = string.Empty; return true; } statue = null!; source = default; error = "石像不存在"; return false; }
    private bool TryPost(SideState state, LedgerKind kind, int amount, out string error)
    {
        if (amount >= 0) { if (state.Gold < amount) { error = $"金币不足，差额 {amount - state.Gold}"; return false; } state.Gold -= amount; }
        else { var requested = -amount; var credited = Math.Min(requested, RuleConfig.GoldCap - state.Gold); state.Gold += credited; }
        error = string.Empty; return true;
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

