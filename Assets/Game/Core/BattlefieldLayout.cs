namespace ClashOfKingdoms
{
internal static class BattlefieldLayout
{
    public const int Width=1280, Span=3*Width, Row=72;
    public const int Left=208, Col=96, Gap=40, RearColumns=3, Gate=Left+RearColumns*Col+Gap/2;
    private const double WestGate=3, EastGate=21;
    public const double PixelsPerUnit=(Span-2*Gate)/(EastGate-WestGate);

    public static double WorldX(double x) => WestGate+(x-Gate)/PixelsPerUnit;
    public static double PixelX(double worldX) => Gate+(worldX-WestGate)*PixelsPerUnit;

    public static Vec2 Spawn(Side side,Cell cell)
    {
        double x=Left+(cell.Col-.5)*Col+(cell.Col>RearColumns?Gap:0);
        return new Vec2(WorldX(side==Side.Player?x:Span-x),RuleConfig.GridRows+.5-cell.Row);
    }

    public static double DistanceToEnemyGate(SoldierState unit) =>
        unit.Side==Side.Player ? EastGate-unit.Position.X : unit.Position.X-WestGate;

    public static bool IsHome(Side side,double x) =>
        side==Side.Player ? x<WorldX(Width) : x>=WorldX(2*Width);

    public static bool CanTarget(Vec2 point) =>
        point.X>=WorldX(Left) && point.X<=WorldX(Span-Left) && point.Y>=0 && point.Y<=RuleConfig.GridRows;
}
}
