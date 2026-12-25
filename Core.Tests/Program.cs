using ClashOfKingdoms;

static class AssertEx
{
    public static void True(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static void Equal<T>(T expected, T actual, string message) where T : notnull
    { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"{message}: expected {expected}, got {actual}"); }
}

public static class Program
{
public static void Main()
{
var rules = RuleConfig.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Troops.txt")),
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Upgrades.txt")),
    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Spells.txt")));
AssertEx.Equal(100, rules.Evolutions.Values.SelectMany(x => x).Sum(x => x.Tiers.Count), "all upgrade steps");
AssertEx.Equal(3, rules.Evolutions["O7"][0].Tiers.Count, "O7 A3");
AssertEx.Equal(405, rules.Evolutions["H3"][0].Tiers[1].Apply(rules.Units["H3"]).MaxHp, "absolute tier growth");
AssertEx.True(rules.Validate(out var issues), string.Join("; ", issues));
AssertEx.Equal(21, rules.Units.Count, "unit count");
AssertEx.Equal(10, rules.Units.Values.Count(x => x.Range == RangeClass.Melee), "melee count");
AssertEx.Equal(11, rules.Units.Values.Count(x => x.Range == RangeClass.Ranged), "ranged count");
AssertEx.True(Math.Abs(rules.Units["H1"].Speed-.8)<.000001, "movement speed scale");
AssertEx.True(Math.Abs(rules.Units["H4"].Reach-3)<.000001, "ranged reach scale");
AssertEx.True(Math.Abs(rules.Evolutions["H4"][0].Tiers[0].Apply(rules.Units["H4"]).Reach-3.4)<.000001, "ranged reach growth scale");

var deck = new[] { "H1", "H2", "H3", "H4", "H5", "H6", "H7" };
AssertEx.True(DeckValidator.Validate(rules, deck, out _), "legal deck");
AssertEx.True(!DeckValidator.Validate(rules, new[] { "H1", "H2", "H3", "H4", "H5", "H6" }, out _), "short deck rejected");

AssertEx.Equal(103, Economy.RoundReward(100, 1), "round one reward");
AssertEx.Equal(130, Economy.RoundReward(100, 10), "round ten reward");
AssertEx.Equal(3, Economy.KillReward(150), "kill reward");
AssertEx.Equal(6, Economy.BreachReward(150), "breach reward");
AssertEx.Equal(1, Economy.BreachDamage(149), "breach damage low");
AssertEx.Equal(2, Economy.BreachDamage(399), "breach damage medium");
AssertEx.Equal(3, Economy.BreachDamage(400), "breach damage high");

var game = new GameController(rules, new Random(7));
AssertEx.True(game.ConfirmDeck(deck, Difficulty.Normal, out var deckError), deckError);
AssertEx.Equal(700, game.GetSide(Side.Player).Gold, "initial gold");
AssertEx.True(game.Build(Side.Player, "H3", new Cell(1, 1), out _), "build knight");
AssertEx.Equal(580, game.GetSide(Side.Player).Gold, "build cost");
AssertEx.True(game.Move(Side.Player, 1, new Cell(1, 2), out _), "move before spawn");
AssertEx.True(game.Sell(Side.Player, 1, 0, out _), "sell before spawn");
AssertEx.Equal(700, game.GetSide(Side.Player).Gold, "refund before spawn");
AssertEx.True(game.Build(Side.Player, "H3", new Cell(1, 1), out _), "rebuild knight");

game.Advance(34_999);
AssertEx.Equal(0, game.Wave, "no wave before 35 sec");
game.Advance(1);
AssertEx.Equal(1, game.Wave, "first wave at 35 sec");
AssertEx.Equal(1, game.GetSide(Side.Player).Soldiers.Count, "first spawn");
AssertEx.True(!game.Move(Side.Player, 2, new Cell(1, 2), out _), "move locked after spawn");
AssertEx.True(!game.Sell(Side.Player, 2, 0, out _), "stale quote rejected after spawn");
AssertEx.True(game.Sell(Side.Player, 2, 1, out _), "sell after spawn with half refund");
AssertEx.Equal(640, game.GetSide(Side.Player).Gold, "half refund");

var hit = Combat.ResolveHit(100, AttackType.Normal, ArmorType.Medium, 25, rules, 1, 1);
AssertEx.Equal(104, hit.Damage, "normal damage against medium armor");
AssertEx.Equal(80, Combat.ResolveHit(100, AttackType.Normal, ArmorType.Light, 0, rules).Damage, "normal/light counter");
AssertEx.Equal(130, Combat.ResolveHit(100, AttackType.Pierce, ArmorType.Light, 0, rules).Damage, "pierce/light counter");
AssertEx.Equal(130, Combat.ResolveHit(100, AttackType.Magic, ArmorType.Heavy, 0, rules).Damage, "magic/heavy counter");

var battle = new GameController(rules, new Random(9));
AssertEx.True(battle.ConfirmDeck(deck, Difficulty.Normal, out var battleError), battleError);
 #pragma warning disable CS0618
 battle.SetDeckForTest(Side.Computer, new[] { "O1", "O2", "O3", "O4", "O5", "O6", "O7" });
 #pragma warning restore CS0618
AssertEx.True(battle.Build(Side.Player, "H1", new Cell(1, 1), out _), "build player attacker");
AssertEx.True(battle.Build(Side.Computer, "O1", new Cell(1, 1), out _), "build computer attacker");
battle.Advance(RuleConfig.PreparationMs);
AssertEx.Equal(1, battle.Wave, "battle first wave");
battle.SetSoldierPositionForTest(Side.Player, 1, new Vec2(20.9, 3));
battle.Advance(1_000);
AssertEx.Equal(99, battle.GetSide(Side.Computer).Hp, "low-cost breach damage");
AssertEx.Equal(644, battle.GetSide(Side.Player).Gold, "breach reward is doubled kill reward");
AssertEx.Equal(0, battle.GetSide(Side.Player).Soldiers.Count, "breaching soldier leaves battle");

var simultaneous = new GameController(rules, new Random(11));
AssertEx.True(simultaneous.ConfirmDeck(deck, Difficulty.Normal, out var simultaneousError), simultaneousError);
 simultaneous.SetDeckForTest(Side.Computer, deck);
AssertEx.True(simultaneous.Build(Side.Player, "H1", new Cell(1, 1), out _), "build simultaneous player");
AssertEx.True(simultaneous.Build(Side.Computer, "H1", new Cell(1, 1), out _), "build simultaneous computer");
simultaneous.SetSideHpForTest(Side.Player, 1);
simultaneous.SetSideHpForTest(Side.Computer, 1);
simultaneous.Advance(RuleConfig.PreparationMs);
simultaneous.SetSoldierPositionForTest(Side.Player, 1, new Vec2(20.9, 3));
simultaneous.SetSoldierPositionForTest(Side.Computer, 2, new Vec2(3.1, 3));
simultaneous.Advance(1_000);
AssertEx.True(simultaneous.Outcome.HasValue, "simultaneous outcome exists");
AssertEx.Equal(OutcomeKind.Draw, simultaneous.Outcome!.Value.Kind, "simultaneous zero hp is draw");
AssertEx.Equal(1, simultaneous.FinalReportCount, "final report published once");

var empty = new GameController(rules, new Random(13));
AssertEx.True(empty.ConfirmDeck(deck, Difficulty.Normal, out var emptyError), emptyError);
empty.Advance(RuleConfig.PreparationMs + RuleConfig.RoundMs * RuleConfig.MaxRounds);
AssertEx.Equal(50, empty.Wave, "empty match ends on wave 50");
AssertEx.Equal(9_525, empty.GetSide(Side.Player).Gold, "round rewards respect the gold cap");
AssertEx.Equal(OutcomeKind.Deadline, empty.Outcome!.Value.Kind, "empty match deadline result");

var evolution = new GameController(rules, new Random(17));
AssertEx.True(evolution.ConfirmDeck(deck, Difficulty.Normal, out var evolutionError), evolutionError);
AssertEx.True(evolution.Build(Side.Player, "H3", new Cell(1, 1), out _), "build evolution knight");
AssertEx.True(evolution.Evolve(Side.Player, 1, "H3-A", 1, out var evolutionMessage), evolutionMessage);
AssertEx.Equal(500, evolution.GetSide(Side.Player).Gold, "evolution cost");
AssertEx.Equal(1, evolution.GetSide(Side.Player).Statues.Single().Value.EvolutionTier, "evolution tier");
evolution.Advance(RuleConfig.PreparationMs);
AssertEx.Equal(345, evolution.GetSide(Side.Player).Soldiers.Single().Value.MaxHp, "evolved birth snapshot");
AssertEx.True(evolution.Preview(Side.Player,"H4",new Cell(1,2))[new Cell(1,2)].Count==0,"no backwards cover");
AssertEx.True(evolution.Build(Side.Player,"H3",new Cell(1,3),out _),"build cover partner");
AssertEx.True(evolution.Preview(Side.Player,"H4",new Cell(1,2))[new Cell(1,2)].Contains("Cover"),"preview cover");
AssertEx.Equal(100,empty.Rounds.Count,"both reports for 50 waves");
AssertEx.Equal(250,empty.Rounds.Last().Reward,"last income");

var formations = new GameController(rules, new Random(19));
AssertEx.True(formations.ConfirmDeck(deck, Difficulty.Normal, out var formationsError), formationsError);
AssertEx.True(formations.Build(Side.Player, "H1", new Cell(1, 1), out _), "build iron wall one");
AssertEx.True(formations.Build(Side.Player, "H2", new Cell(2, 1), out _), "build iron wall two");
AssertEx.True(formations.Build(Side.Player, "H3", new Cell(3, 1), out _), "build iron wall three");
AssertEx.True(formations.Build(Side.Player, "H4", new Cell(1, 4), out _), "build cover ranged");
AssertEx.True(formations.Build(Side.Player, "H5", new Cell(2, 4), out _), "build volley ranged one");
AssertEx.True(formations.Build(Side.Player, "H4", new Cell(3, 4), out _), "build volley ranged two");
AssertEx.True(formations.Build(Side.Player, "H1", new Cell(1, 5), out _), "build cover melee");
formations.Advance(RuleConfig.PreparationMs);
var spawned = formations.GetSide(Side.Player).Soldiers.Values.ToArray();
AssertEx.True(spawned.First(x => x.Definition.Id == "H1").FormationIds.Contains("IronWall"), "iron wall effect");
AssertEx.True(spawned.Where(x => x.Definition.Id == "H4").Any(x => x.FormationIds.Contains("Cover")), "cover effect");
AssertEx.True(spawned.Where(x => x.Definition.Id == "H4").Any(x => x.FormationIds.Contains("Volley")), "volley effect");
AssertEx.Equal(22, spawned.First(x => x.Definition.Id == "H1").Shield, "iron wall shield uses birth hp");

var strategy = new GameController(rules, new Random(23));
AssertEx.True(strategy.ConfirmDeck(deck, Difficulty.Normal, out var strategyError), strategyError);
AssertEx.True(strategy.Build(Side.Player, "H1", new Cell(1, 1), out _), "build strategy soldier");
strategy.Advance(RuleConfig.PreparationMs);
AssertEx.True(strategy.UseStrategy(Side.Player, StrategyKind.Charge, out var chargeError), chargeError);
AssertEx.Equal(45_900L, strategy.GetStrategyCooldownRemaining(Side.Player), "strategy shared cooldown");
AssertEx.True(!strategy.UseStrategy(Side.Player, StrategyKind.Hold, out _), "strategy cannot be reused during cooldown");
var strategySoldier = strategy.GetSide(Side.Player).Soldiers.Values.Single();
var beforeCharge = strategySoldier.Position;
strategy.Advance(1_000);
AssertEx.True(strategySoldier.Position.X > beforeCharge.X + 1, "charge doubles movement");
strategy.Advance(45_000);
AssertEx.Equal(0L, strategy.GetStrategyCooldownRemaining(Side.Player), "strategy cooldown expires");

var ai = new GameController(rules, new Random(29));
AssertEx.True(ai.ConfirmDeck(deck, Difficulty.Normal, out var aiError), aiError);
AssertEx.True(ai.ComputerAct(Difficulty.Easy, out aiError), aiError);
AssertEx.Equal(1, ai.GetSide(Side.Computer).Statues.Count, "easy computer builds");
AssertEx.True(ai.ComputerAct(Difficulty.Normal, out aiError), aiError);
AssertEx.Equal(2, ai.GetSide(Side.Computer).Statues.Count, "normal computer builds");

var settingsPath = Path.Combine(Path.GetTempPath(), "clash-of-kingdoms-settings.json");
var settingsStore = new SettingsStore(settingsPath);
AssertEx.True(settingsStore.Save(new UserSettings(.5, false, false, true, 1280, 720), out var settingsError), settingsError);
var loadedSettings = settingsStore.Load();
AssertEx.Equal(1280, loadedSettings.Width, "settings width persists");
AssertEx.True(!settingsStore.Save(new UserSettings(2, false, false, false, 1280, 720), out _), "invalid settings rejected");
File.Delete(settingsPath);
AcceptanceChecks.Run(rules);
BattleChecks.Run(rules);
SkillChecks.Run(rules);
Console.WriteLine("Core tests passed");
}
}
