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
var rules = RuleConfig.CreateDefault();
AssertEx.True(rules.Validate(out var issues), string.Join("; ", issues));
AssertEx.Equal(21, rules.Units.Count, "unit count");
AssertEx.Equal(10, rules.Units.Values.Count(x => x.Range == RangeClass.Melee), "melee count");
AssertEx.Equal(11, rules.Units.Values.Count(x => x.Range == RangeClass.Ranged), "ranged count");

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
Console.WriteLine("Core tests passed");
}
}
