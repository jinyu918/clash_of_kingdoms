namespace ClashOfKingdoms.Demo
{
internal sealed class MatchClock
{
    private long nextAI=1200;
    public double RemainderMs { get; private set; }
    public int Speed { get; private set; }=1;

    public void CycleSpeed() => Speed=Speed==1 ? 2 : Speed==2 ? 4 : 1;
    public void DisableComputer() => nextAI=long.MaxValue;

    public void Advance(GameController game,double seconds,Difficulty difficulty)
    {
        RemainderMs+=seconds*1000d*Speed;
        while (RemainderMs>=25 && game.Report==null)
        {
            game.Advance(25);
            RemainderMs-=25;
            if (game.NowMs>=nextAI && game.Wave<RuleConfig.MaxRounds)
            {
                game.ComputerAct(difficulty,out _);
                nextAI+=difficulty switch { Difficulty.Easy=>6500, Difficulty.Normal=>4000, _=>1500 };
            }
        }
    }
}
}
