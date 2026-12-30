using ClashOfKingdoms;

static class AssertEx
{
    public static void True(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    public static void Equal<T>(T expected, T actual, string message)
        where T : notnull
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{message}: expected {expected}, got {actual}");
    }
}

public static class Program
{
internal static RuleConfig LoadRules(string? troops=null, string? upgrades=null)
{
    string Table(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name+".txt"));
    return RuleConfig.Read(troops ?? Table("Troops"), upgrades ?? Table("Upgrades"), Table("Spells"), Table("MatchRules"));
}

public static void Main(string[] args)
{
var rules = LoadRules();
if (args.Length == 3 && args[0] is "--balance" or "--recommended")
{
    BalanceMatches.Run(rules, int.Parse(args[1]), int.Parse(args[2]), args[0] == "--recommended");
    return;
}

AssertEx.True(rules.Validate(out var issues), string.Join("; ", issues));
AssertEx.Equal(21, rules.Units.Count, "v0.3 unit count");
AssertEx.Equal(10, rules.Units.Values.Count(x => x.Range == RangeClass.Melee), "v0.3 melee count");
AssertEx.Equal(11, rules.Units.Values.Count(x => x.Range == RangeClass.Ranged), "v0.3 ranged count");
AssertEx.Equal(74, rules.Evolutions.Values.SelectMany(x => x).Sum(x => x.Tiers.Count), "v0.5 tier count");
AssertEx.Equal(42, rules.Evolutions.Values.SelectMany(x => x).Count(), "v0.3 route count");

var deck = new[] { "H1", "H2", "H3", "H4", "H5", "H6", "H7" };
AssertEx.True(DeckValidator.Validate(rules, deck, out var deckError), deckError);
var sortie = new GameController(rules, new Random(31));
AssertEx.True(sortie.ConfirmDeck(deck, Difficulty.Normal, out _), "start sortie");
sortie.SetDeckForTest(Side.Computer, deck);
sortie.GetSide(Side.Player).Gold = 1000;
for (int row = 1; row <= 6; row++)
    AssertEx.True(sortie.Build(Side.Player, "H1", new Cell(row, 7), out _), "build melee column");
AssertEx.True(sortie.Build(Side.Computer, "H2", new Cell(3, 8), out _), "build single target");
sortie.Advance(RuleConfig.PreparationMs);
var column = sortie.GetSide(Side.Player).Soldiers.Values;
var startX = BattlefieldLayout.Spawn(Side.Player, new Cell(1, 7)).X;
sortie.Advance(1000);
AssertEx.Equal(6, column.Count(s => s.Position.X > startX), "all melee soldiers leave their statues together");

var hardGame = new GameController(rules, new Random(7));
AssertEx.True(hardGame.ConfirmDeck(new[] { "H1", "H2", "H3", "H4", "H5", "H6", "H7" }, Difficulty.Hard, out var hardDeckError), hardDeckError);
var hardDeck = hardGame.GetSide(Side.Computer).Deck;
AssertEx.True(hardDeck.Any(id => rules.Units[id].AttackType == AttackType.Magic), "hard deck adapts attack type");
AssertEx.True(hardDeck.Any(id => rules.Units[id].MaxHp >= 400), "hard deck includes frontline");
var hardTactic = new GameController(rules, new Random(31));
AssertEx.True(hardTactic.ConfirmDeck(deck, Difficulty.Hard, out var hardTacticError), hardTacticError);
hardTactic.SetDeckForTest(Side.Computer, deck);
AssertEx.True(hardTactic.Build(Side.Player, "H1", new Cell(1, 1), out _), "hard tactic player build");
AssertEx.True(hardTactic.Build(Side.Computer, "H1", new Cell(1, 1), out _), "hard tactic computer build");
hardTactic.Advance(RuleConfig.PreparationMs);
hardTactic.GetSide(Side.Player).Soldiers.Values.Single().Hp = 1;
hardTactic.GetSide(Side.Computer).Gold = 500;
foreach (var soldier in hardTactic.GetSide(Side.Player).Soldiers.Values.Concat(hardTactic.GetSide(Side.Computer).Soldiers.Values))
    soldier.HoldUntilMs = long.MaxValue;
AssertEx.True(hardTactic.ComputerAct(Difficulty.Hard, out _), "hard tactic action");
AssertEx.True(hardTactic.CombatEvents.Any(x => !x.Breach && x.AttackerSide == Side.Computer), "hard tactic lightning kill");
AssertEx.Equal(1024, rules.Evolutions["H1"][0].Tiers[1].Apply(rules.Units["H1"]).MaxHp, "H1 A2 health");
AssertEx.Equal(20, rules.Evolutions["H1"][0].Tiers[1].Apply(rules.Units["H1"]).Armor, "H1 A2 armor");
AssertEx.Equal(50, rules.Evolutions["H1"][1].Tiers[2].Apply(rules.Units["H1"]).Attack, "H1 B3 attack");
AssertEx.True(Math.Abs(rules.Evolutions["H1"][1].Tiers[2].Apply(rules.Units["H1"]).AttacksPerSecond - 1.25) < 0.000001, "H1 B3 rate");
AssertEx.Equal(1, Economy.KillReward(50), "kill reward");
AssertEx.Equal(6, Economy.BreachReward(150), "breach reward");
AssertEx.Equal(0, Economy.ComebackRoundBonus(100, 100, 114), "no comeback bonus below threshold");
AssertEx.Equal(15, Economy.ComebackRoundBonus(100, 85, 100), "15 point comeback bonus");
AssertEx.Equal(30, Economy.ComebackRoundBonus(100, 70, 100), "30 point comeback bonus");
AssertEx.Equal(45, Economy.ComebackRoundBonus(100, 55, 100), "45 point comeback bonus");
AssertEx.Equal(6, Economy.KillReward(250, true), "comeback kill bonus");
AssertEx.Equal(60, Combat.ResolveHit(100, AttackType.Normal, ArmorType.Light, 50, rules).Damage, "50 armor reduces damage by 40 percent");
AssertEx.Equal(36, Combat.ResolveHit(36, AttackType.Magic, ArmorType.Heavy, 14, rules).Damage, "mage vs knight");
AcceptanceChecks.Balance(rules);
AssertEx.Equal(100, Combat.ResolveHit(100, AttackType.Normal, ArmorType.Light, 0, rules).Damage, "normal/light");
AssertEx.True(Math.Abs(BattlefieldLayout.Row - 72) < .001, "world grid keeps original scale");

static GameController Start(RuleConfig config, IReadOnlyList<string>? playerDeck = null)
{
    var game = new GameController(config, new Random(7));
    var deckToUse = playerDeck ?? new[] { "H1", "H2", "H3", "H4", "H5", "H6", "H7" };
    AssertEx.True(game.ConfirmDeck(deckToUse, Difficulty.Normal, out var error), error);
    game.SetDeckForTest(Side.Computer, deckToUse);
    return game;
}

var griffin = rules.Units["H7"];
AssertEx.True(griffin is { Name: "狮鹫骑手", Range: RangeClass.Ranged, Flying: true, Role: "连锁法伤",
    Cost: 480, MaxHp: 638, Attack: 49, AttacksPerSecond: 1, Speed: 1, Reach: 8d/3,
    AttackType: AttackType.Magic, ArmorType: ArmorType.Heavy, Armor: 16, Passive: "雷链" }, "griffin base stats");
foreach (var (tier, percent) in new[] { (0, 65), (1, 65) })
{
    var match = Start(rules);
    var blue = match.GetSide(Side.Player);
    var red = match.GetSide(Side.Computer);
    blue.Gold = 1500;
    red.Gold = 750;
    AssertEx.True(match.Build(Side.Player, "H7", new Cell(2, 2), out _), "build griffin");
    for (int level = 1; level <= tier; level++)
        AssertEx.True(match.Evolve(Side.Player, 1, "H7-A", level, out _), "upgrade lightning");
    for (int i = 1; i <= 5; i++)
        AssertEx.True(match.Build(Side.Computer, "H4", new Cell(i, 1), out _), "build targets");
    match.Advance(RuleConfig.PreparationMs);
    var rider = blue.Soldiers.Values.Single();
    rider.Position = new Vec2(10, 3);
    rider.NextCast = long.MaxValue;
    var targets = red.Soldiers.Values.ToArray();
    double[] offsets = { 0, 1.5, .5, 2.01, 1 };
    var jumps = new List<(long from, long to)>();
    match.LightningJump += (_, from, to) => jumps.Add((from.Id, to.Id));
    for (int i = 0; i < targets.Length; i++)
    {
        targets[i].Position = new Vec2(10 + (4 + offsets[i])*2/3, 3);
        targets[i].MaxHp = targets[i].Hp = 300;
        targets[i].HoldUntilMs = targets[i].NextAttackMs = long.MaxValue;
    }
    match.Advance(25);
    AssertEx.True(match.Shots.Single().Target == targets[0] && !rider.Moving, "shoot at the scaled reach boundary");
    var hit = Combat.ResolveHit(rider.Attack, AttackType.Magic, ArmorType.Light, 5, rules).Damage;
    var chain = Combat.ResolveHit(rider.Attack, AttackType.Magic, ArmorType.Light, 5, rules, percent / 100d).Damage;
    match.Advance(1650);
    AssertEx.Equal(300 - hit * 2, targets[0].Hp, "two normal hits without duel stacks");
    AssertEx.True(targets.Skip(1).All(x => x.Hp == 300), "no early chain");
    match.Advance(1250);
    AssertEx.True(targets.Select(x => x.Hp).SequenceEqual(new[] { 300 - 3 * hit, 300, 300 - chain, 300, 300 - chain }),
        "third hit chains to the nearest two other enemies");
    AssertEx.True(jumps.SequenceEqual(new[] { (targets[0].Id, targets[2].Id), (targets[2].Id, targets[4].Id) }),
        "lightning links follow the actual damage targets");
    targets[2].Position = new Vec2(18, 3);
    targets[4].Position = new Vec2(14, 3);
    targets[1].Position = new Vec2(17, 3);
    targets[0].Hp = 300;
    match.Advance(3000);
    AssertEx.Equal(300 - 2 * chain, targets[4].Hp, "sixth hit includes the scaled chain boundary");
    AssertEx.Equal(300, targets[3].Hp, "chain excludes enemies just outside the scaled chain radius");
}

var aLine = Start(rules);
AssertEx.True(aLine.Build(Side.Player, "H1", new Cell(1, 1), out _), "build H1 A");
AssertEx.True(aLine.Evolve(Side.Player, 1, "H1-A", 1, out _), "H1 A1");
AssertEx.True(aLine.Evolve(Side.Player, 1, "H1-A", 2, out _), "H1 A2");
AssertEx.Equal(700, 700 - aLine.GetSide(Side.Player).Gold, "H1 A total investment");
aLine.Advance(RuleConfig.PreparationMs);
var aSoldier = aLine.GetSide(Side.Player).Soldiers.Values.Single();
AssertEx.Equal(1024, aSoldier.MaxHp, "H1 A max hp");
AssertEx.Equal(20, aSoldier.CurrentArmor, "H1 A armor");

var bLine = Start(rules);
AssertEx.True(bLine.Build(Side.Player, "H1", new Cell(1, 1), out _), "build H1 B");
AssertEx.True(bLine.Evolve(Side.Player, 1, "H1-B", 1, out _), "H1 B1");
AssertEx.True(bLine.Evolve(Side.Player, 1, "H1-B", 2, out _), "H1 B2");
AssertEx.True(bLine.Evolve(Side.Player, 1, "H1-B", 3, out _), "H1 B3");
AssertEx.Equal(700, 700 - bLine.GetSide(Side.Player).Gold, "H1 B total investment");
bLine.Advance(RuleConfig.PreparationMs);
var bSoldier = bLine.GetSide(Side.Player).Soldiers.Values.Single();
AssertEx.Equal(50, bSoldier.Attack, "H1 B attack");
AssertEx.True(Math.Abs(bSoldier.Rate - 1.25) < 0.000001, "H1 B rate");

var druid = Start(rules, new[] { "E2", "E3", "E6", "H4", "H5", "H6", "H7" });
AssertEx.True(druid.Build(Side.Player, "E6", new Cell(1, 1), out _), "build druid");
druid.Advance(RuleConfig.PreparationMs);
var druidSoldier = druid.GetSide(Side.Player).Soldiers.Values.Single();
druidSoldier.Hp = 162;
druid.Advance(1);
AssertEx.Equal(162, druidSoldier.Hp, "druid stays at 60 percent");
druidSoldier.Hp = 161;
druid.Advance(1);
AssertEx.Equal(313, druidSoldier.Hp, "druid bear heal");
AssertEx.Equal(420, druidSoldier.MaxHp, "druid bear max hp");
AssertEx.Equal(30, druidSoldier.Attack, "druid bear attack");
AssertEx.Equal(16, druidSoldier.CurrentArmor, "druid bear armor");

var priest = Start(rules, new[] { "H1", "O2", "E3", "E5", "H5", "H6", "H7" });
AssertEx.True(priest.Build(Side.Player, "E5", new Cell(1, 1), out _), "build priest");
AssertEx.True(priest.Build(Side.Player, "O2", new Cell(2, 1), out _), "build tauren");
priest.Advance(RuleConfig.PreparationMs);
var tauren = priest.GetSide(Side.Player).Soldiers.Single(x => x.Value.Definition.Id == "O2").Value;
tauren.Hp = 300;
priest.Advance(6000);
AssertEx.Equal(342, tauren.Hp, "priest moonwell base heal");
AssertEx.True(priest.BuySpell(Side.Player, SpellKind.Heal, out _), "buy healing spell");
var spellHits = new List<SoldierState[]>();
priest.SpellCast += (card,point,targets) => spellHits.Add(targets);
AssertEx.True(priest.CastSpell(Side.Player, SpellKind.Heal, tauren.Position, out _), "cast healing spell");
AssertEx.True(!priest.CastSpell(Side.Player, SpellKind.Heal, tauren.Position, out _), "heal on cooldown");
AssertEx.True(spellHits.Single().SequenceEqual(new[] { tauren }), "only successful casts notify wounded targets");
AssertEx.Equal(412, tauren.Hp, "commander heal still restores health");
AssertEx.Equal(0, tauren.HealingDone, "receiving a commander heal earns no unit contribution");
AssertEx.Equal(42, priest.GetSide(Side.Player).Soldiers.Values.Single(x => x.Definition.Id == "E5").HealingDone,
    "only the priest's own healing counts");

var pursuit = Start(rules);
AssertEx.True(pursuit.Build(Side.Player, "H4", new Cell(3, 1), out _), "build ranged pursuer");
AssertEx.True(pursuit.Build(Side.Computer, "H1", new Cell(3, 8), out _), "build enemy target");
pursuit.Advance(RuleConfig.PreparationMs);
var ranged = pursuit.GetSide(Side.Player).Soldiers.Values.Single();
var enemy = pursuit.GetSide(Side.Computer).Soldiers.Values.Single();
var beforeX = ranged.Position.X;
pursuit.Advance(1000);
AssertEx.True(ranged.Position.X > beforeX && ranged.Position.X < enemy.Position.X, "ranged units pursue before firing");

var comeback = Start(rules);
comeback.SetSideHpForTest(Side.Player, 50);
comeback.SetSideHpForTest(Side.Computer, 100);
comeback.Advance(RuleConfig.PreparationMs + RuleConfig.RoundMs);
AssertEx.Equal(103, comeback.Rounds.Single(x => x.Side == Side.Player).Reward, "base comeback round income");
AssertEx.Equal(46, comeback.Rounds.Single(x => x.Side == Side.Player).ComebackGold, "comeback round bonus income");
AssertEx.Equal(103, comeback.Rounds.Single(x => x.Side == Side.Computer).Reward, "leading round income");

var cappedComeback = Start(rules);
cappedComeback.SetSideHpForTest(Side.Player, 50);
cappedComeback.SetSideHpForTest(Side.Computer, 100);
cappedComeback.GetSide(Side.Player).Gold = RuleConfig.GoldCap - 10;
cappedComeback.Advance(RuleConfig.PreparationMs + RuleConfig.RoundMs);
AssertEx.Equal(RuleConfig.GoldCap, cappedComeback.GetSide(Side.Player).Gold, "comeback income respects gold cap");

var comebackKill = Start(rules);
AssertEx.True(comebackKill.Build(Side.Player, "H4", new Cell(1, 1), out _), "build comeback killer");
AssertEx.True(comebackKill.Build(Side.Computer, "H1", new Cell(1, 1), out _), "build comeback target");
comebackKill.Advance(RuleConfig.PreparationMs);
comebackKill.SetSideHpForTest(Side.Player, 40);
comebackKill.SetSideHpForTest(Side.Computer, 80);
foreach (var soldier in comebackKill.GetSide(Side.Player).Soldiers.Values.Concat(comebackKill.GetSide(Side.Computer).Soldiers.Values))
    soldier.HoldUntilMs = long.MaxValue;
var target = comebackKill.GetSide(Side.Computer).Soldiers.Values.Single();
target.Hp = 1;
AssertEx.True(comebackKill.BuySpell(Side.Player, SpellKind.Lightning, out _), "buy comeback lightning");
AssertEx.True(comebackKill.CastSpell(Side.Player, SpellKind.Lightning, target.Position, out _), "cast comeback lightning");
var comebackKillEntry = comebackKill.GetSide(Side.Player).Ledger.Last(x => x.Kind == LedgerKind.KillReward);
AssertEx.Equal(4, comebackKillEntry.Applied, "comeback kill income");

var telemetry = Start(rules);
AssertEx.True(telemetry.Build(Side.Player, "H4", new Cell(1, 1), out _), "telemetry attacker build");
AssertEx.True(telemetry.Build(Side.Computer, "H1", new Cell(1, 1), out _), "telemetry target build");
telemetry.Advance(RuleConfig.PreparationMs);
var telemetryAttacker = telemetry.GetSide(Side.Player).Soldiers.Values.Single();
var telemetryTarget = telemetry.GetSide(Side.Computer).Soldiers.Values.Single();
telemetryAttacker.Position = new Vec2(10, 3);
telemetryTarget.Position = new Vec2(11, 3);
telemetryTarget.Hp = 100;
telemetryTarget.HoldUntilMs = long.MaxValue;
telemetry.Advance(2000);
telemetry.SetSideHpForTest(Side.Computer, 0);
telemetry.Advance(1);
AssertEx.True(telemetry.Report != null, "telemetry report created");
var telemetryHero = telemetry.Report!.Heroes.Single(x => x.Side == Side.Player && x.UnitId == "H4");
var telemetryTargetHero = telemetry.Report.Heroes.Single(x => x.Side == Side.Computer && x.UnitId == "H1");
AssertEx.True(telemetryHero.DamageDone > 0, "telemetry damage recorded");
AssertEx.True(telemetryTargetHero.DamageTaken + telemetryTargetHero.ShieldedDamage > 0, "telemetry damage taken recorded");

var ranking = Start(rules);
AssertEx.True(ranking.Build(Side.Player, "H4", new Cell(1, 1), out _), "build archer");
AssertEx.True(ranking.Build(Side.Player, "H5", new Cell(2, 1), out _), "build first mage");
AssertEx.True(ranking.Build(Side.Player, "H5", new Cell(3, 1), out _), "build second mage");
ranking.Advance(RuleConfig.PreparationMs);
var troops = ranking.GetSide(Side.Player).Soldiers.Values;
troops.Single(x => x.Definition.Id == "H4").DamageDone = 101;
var mages = troops.Where(x => x.Definition.Id == "H5").ToArray();
mages[0].DamageDone = 120;
mages[1].DamageDone = 81;
ranking.SetSideHpForTest(Side.Computer, 0);
ranking.Advance(1);
var ranked = ranking.Report!.Heroes;
AssertEx.Equal("H4", ranked[0].UnitId, "101 per archer outranks 201 across two mages");
AssertEx.Equal(201, ranked[1].DamageDone, "mage damage total preserved");
AssertEx.Equal(2, ranked[1].Spawned, "both mages counted");
AssertEx.Equal(100.5, ranked[1].ImpactPerUnit, "keep fractional impact per unit");

ComputerChecks.Run(rules);
EvolutionChecks.Run(rules);
}
}
