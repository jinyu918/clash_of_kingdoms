using System.Collections;
using System.IO;
using System.Linq;
using ClashOfKingdoms.Demo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ClashOfKingdoms.Tests
{
public class MatchPlayMode
{
    private KingdomsDemo ui;
    private Vector2 viewport;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        yield return SceneManager.LoadSceneAsync("Main");
        yield return null;
        ui=Object.FindObjectOfType<KingdomsDemo>();
        Assert.IsNotNull(ui);
        Assert.IsNotNull(ui.GetComponent<Camera>());
        foreach (string name in new[] {"Citadel","Pass","Legion","Circle"})
            Assert.IsNotNull(Resources.Load<Texture2D>("Art/"+name),name);
        Assert.IsNull(ui.CurrentMatch);
    }

    private void Send(EventType type,int x,int y)
    {
        var point=new Vector2(x,y)*(viewport.x/1280);
        ui.ProcessEvent(type,0,point,viewport);
    }

    private void Click(int x,int y)
    {
        Send(EventType.MouseDown,x,y);
        Send(EventType.MouseUp,x,y);
    }

    private void Drag(int from,int to)
    {
        Send(EventType.MouseDown,from,290);
        Send(EventType.MouseDrag,to,290);
        Send(EventType.MouseUp,to,290);
    }

    private GameController StartGame(int width)
    {
        viewport=new Vector2(width,width*9/16);
        Click(190,430);
        Click(1100,650);
        Assert.IsNull(ui.CurrentMatch,"empty deck rejected");
        Click(865,650);
        Click(1100,650);
        var game=ui.CurrentMatch;
        Assert.NotNull(game);
        Assert.AreEqual(0,game.NowMs);
        return game;
    }

    [Test]
    public void FullscreenAppliesImmediatelyWithoutSavingOtherDraftSettings()
    {
        string file=Path.Combine(Application.temporaryCachePath,System.Guid.NewGuid()+".txt");
        var settings=new SettingsStore(file);
        try
        {
            ui.LoadSettings(settings);
            viewport=new Vector2(1280,720);
            Click(320,496);
            Click(612,226);
            Click(720,337);
            Assert.AreEqual(UserSettings.Default with { Fullscreen=true },settings.Load());
            Click(640,530);
            Assert.IsTrue(settings.Load().Fullscreen);
            Assert.AreEqual(.7,settings.Load().Volume,.001);

            ui.LoadSettings(settings);
            var game=StartGame(1920);
            Click(1190,30);
            Click(720,337);
            Assert.IsFalse(settings.Load().Fullscreen);
            Assert.AreEqual(.7,settings.Load().Volume,.001);
            ui.AdvanceGame(2);
            Assert.AreEqual(0,game.NowMs);
            Assert.AreSame(game,ui.CurrentMatch);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [TestCase(Side.Player)]
    [TestCase(Side.Computer)]
    public void SoldiersKeepTheirPaceAcrossTheCourtyardExit(Side side)
    {
        var game=StartGame(1280);
        game.SetDeckForTest(Side.Computer,game.GetSide(Side.Player).Deck);
        Assert.IsTrue(game.Build(side,"H3",new Cell(3,1),out var error),error);
        game.Advance(RuleConfig.PreparationMs);
        var soldier=game.GetSide(side).Soldiers.Values.Single();
        float start=ForgeMap.X(soldier.Position.X);
        Assert.AreEqual(side==Side.Player?256:3584,start,.001);
        double step=side==Side.Player?12.48:-12.48;
        for (int i=1;i<=245;i++)
        {
            game.Advance(100);
            float current=ForgeMap.X(soldier.Position.X);
            Assert.AreEqual(start+i*step,current,.001,$"after {i*100} ms");
        }
        game.Advance(83);
        Assert.IsEmpty(game.CombatEvents);
        game.Advance(1);
        Assert.IsTrue(game.CombatEvents.Single().Breach);
        Assert.IsEmpty(game.GetSide(side).Soldiers);
    }

    [Test]
    public void ChargeAcrossTheCourtyardExitEndsAtNormalMarchSpeed()
    {
        var game=StartGame(1280);
        Assert.IsTrue(game.Build(Side.Player,"H3",new Cell(3,8),out var error),error);
        game.Advance(RuleConfig.PreparationMs);
        var soldier=game.GetSide(Side.Player).Soldiers.Values.Single();
        Assert.AreEqual(968,ForgeMap.X(soldier.Position.X),.001);
        Assert.IsTrue(game.UseStrategy(Side.Player,StrategyKind.Charge,out error),error);
        game.Advance(2500);
        Assert.AreEqual(1592,ForgeMap.X(soldier.Position.X),.001);
        game.Advance(1000);
        Assert.AreEqual(1716.8f,ForgeMap.X(soldier.Position.X),.001f);
    }

    [Test]
    public void ForgeMapMatchesAllStoneCentersAndPortalLines()
    {
        foreach (var side in new[]{Side.Player,Side.Computer})
        {
            bool mirror=side==Side.Computer;
            for (int r=1;r<=6;r++)
            for (int c=1;c<=8;c++)
            {
                var cell=new Cell(r,c);
                var center=ForgeMap.Center(side,cell);
                float expectedX=256+96*(c-1)+(c>3?40:0);
                Assert.AreEqual(mirror?3840-expectedX:expectedX,center.x);
                Assert.AreEqual(180+72*(r-1),center.y);
                Assert.AreEqual(cell,ForgeMap.CellAt(side,center));
                var world=ForgeMap.World(center);
                Assert.AreEqual(3+(center.x-516)/156d,world.X,.00001);
                Assert.AreEqual(6.5-r,world.Y,.00001);
                Assert.AreEqual(center.x,ForgeMap.X(world.X),.001);
                Assert.AreEqual(center.y,ForgeMap.Y(world.Y),.001);
            }
            for (int x=496;x<536;x++)
                Assert.IsNull(ForgeMap.CellAt(side,new Vector2(mirror?3840-x:x,300)));
        }
        Assert.AreEqual(516,ForgeMap.X(3));
        Assert.AreEqual(3324,ForgeMap.X(21));
        Assert.IsTrue(BattlefieldLayout.IsHome(Side.Player,ForgeMap.World(new Vector2(1279,360)).X));
        Assert.IsFalse(BattlefieldLayout.IsHome(Side.Player,ForgeMap.World(new Vector2(1280,360)).X));
        Assert.IsFalse(BattlefieldLayout.IsHome(Side.Computer,ForgeMap.World(new Vector2(2559,360)).X));
        Assert.IsTrue(BattlefieldLayout.IsHome(Side.Computer,ForgeMap.World(new Vector2(2560,360)).X));
        Assert.AreEqual(460,ForgeMap.MiniX(0));
        Assert.AreEqual(580,ForgeMap.MiniX(1280));
        Assert.AreEqual(700,ForgeMap.MiniX(2560));
        Assert.AreEqual(new Vector2(508,40),ForgeMap.Marker(new Vec2(3,3)));
        Assert.AreEqual(new Vector2(640,40),ForgeMap.Marker(new Vec2(12,3)));
        Assert.AreEqual(new Vector2(772,40),ForgeMap.Marker(new Vec2(21,3)));
        Assert.AreEqual(.32f,ForgeMap.Opacity(0,0),.001);
        Assert.AreEqual(1,ForgeMap.Opacity(132,0),.001);
        for (int x=208;x<3632;x+=3)
            Assert.AreEqual(x,ForgeMap.X(ForgeMap.World(new Vector2(x,360)).X),.001);
    }

    [Test]
    public void ForgeTexturesPreserveSheetDimensionsAndSampling()
    {
        foreach (var (name,w,h) in new[]{ ("Pass",1920,360),("Portal0",1344,1120),("Portal1",1344,1120),
            ("Banner0",800,240),("Banner1",800,240),("Overview",204,34),("Viewport",60,24),
            ("Hover",48,36),("Statue",40,42),("UnitDot",2,2),("Emblems",160,16),
            ("FrameBlue",28,26),("FrameRed",28,26),("FramePlain",28,26),("FrameGold",28,26),
            ("FrameActive",28,26),("FrameGreen",28,26) })
        {
            var image=Resources.Load<Texture2D>(name=="Pass"?"Art/Pass":"Art/Forge/"+name);
            Assert.IsNotNull(image,name);
            Assert.AreEqual(w,image.width,name);
            Assert.AreEqual(h,image.height,name);
            Assert.AreEqual(FilterMode.Point,image.filterMode,name);
            Assert.AreEqual(1,image.mipmapCount,name);
        }
    }

    [TestCase(1280,600)]
    [TestCase(1920,619)]
    public void SkippingCoverTutorialDisarmsPlacementWithoutSpending(int width,int skipY)
    {
        int previous=PlayerPrefs.GetInt("intro",-1);
        try
        {
            PlayerPrefs.SetInt("intro",0);
            viewport=new Vector2(width,width*9/16);
            Click(140,500);
            Click(400,595);
            var team=StartGame(width).GetSide(Side.Player);
            Click(700,650);
            Click(448,324);
            Click(214,650);
            Click(584,324);
            Assert.AreEqual(500,team.Gold);
            Assert.AreEqual(2,team.Statues.Count);

            Send(EventType.MouseDown,1218,skipY);
            Send(EventType.MouseDrag,680,324);
            Send(EventType.MouseUp,680,324);
            Assert.AreEqual(0,PlayerPrefs.GetInt("intro"));
            Assert.AreEqual(0,ui.CameraOffset);
            Assert.AreEqual(2,team.Statues.Count);
            Click(1218,skipY);
            Assert.AreEqual(1,PlayerPrefs.GetInt("intro"),"Skip must dismiss the tutorial");
            Assert.AreEqual(500,team.Gold);
            Assert.AreEqual(2,team.Statues.Count);
            Click(680,324);
            Assert.AreEqual(500,team.Gold,"Skip must exit placement mode");
            Assert.AreEqual(2,team.Statues.Count);
            Click(214,650);
            Click(680,324);
            Assert.AreEqual("H3",team.Statues[new Cell(3,5)].UnitId);
        }
        finally
        {
            if (previous==-1) PlayerPrefs.DeleteKey("intro");
            else PlayerPrefs.SetInt("intro",previous);
            PlayerPrefs.Save();
        }
    }

    [Test]
    public void PannedBoardKeepsStoneAndGateClicksAligned()
    {
        var game=StartGame(1280);
        var team=game.GetSide(Side.Player);
        Click(214,640);
        Drag(790,470);
        Click(196,324);
        Assert.AreEqual(700,team.Gold);
        Click(264,324);
        Assert.AreEqual("H3",team.Statues[new Cell(3,4)].UnitId);
        Click(830,32);
        Assert.AreEqual(16,ui.CameraOffset);
        Click(696,324);
        Assert.AreEqual(580,team.Gold);
        Assert.AreEqual(1,team.Statues.Count);
    }

    [TestCase(1280)]
    [TestCase(1920)]
    public void PlacementAndCameraUseTheSameViewport(int width)
    {
        var game=StartGame(width);
        var team=game.GetSide(Side.Player);
        Click(214,640);
        Drag(1190,70);
        Assert.AreEqual(7,ui.CameraOffset);
        Drag(1190,70);
        Drag(1190,70);
        Assert.AreEqual(16,ui.CameraOffset);
        Assert.IsEmpty(team.Statues);
        Click(640,32);
        Assert.AreEqual(8,ui.CameraOffset);
        Click(35,32);
        Assert.AreEqual(0,ui.CameraOffset);
        Click(516,324);
        Click(108,324);
        Click(1170,420);
        Assert.AreEqual(700,team.Gold);
        Assert.IsEmpty(team.Statues);
        Click(584,324);
        Assert.AreEqual("H3",team.Statues[new Cell(3,4)].UnitId);
        Click(214,640);
        Click(584,324);
        Click(280,540);
        Click(770,480);
        Assert.AreEqual(500,team.Gold);
        Click(790,620);
        ui.AdvanceGame(35);
        Assert.AreEqual(345,team.Soldiers.Values.Single().MaxHp);
        Click(1230,30);
        var paused=game.NowMs;
        ui.AdvanceGame(30);
        Assert.AreEqual(paused,game.NowMs);
        Click(570,230);
        ui.AdvanceGame(27);
        Assert.AreEqual(2,game.Wave);
        Assert.AreEqual(2,team.Spawned);
    }

    [UnityTest]
    public IEnumerator SpellDragPauseAndRestart()
    {
        var game=StartGame(1920);
        Click(214,640);
        Click(584,324);
        Click(85,650);
        yield return new WaitForSecondsRealtime(.32f);
        Click(705,650);
        Click(730,450);
        var team=game.GetSide(Side.Player);
        Assert.IsTrue(game.Owns(Side.Player,SpellKind.Barrier));
        Assert.AreEqual(450,team.Gold);
        ui.AdvanceGame(35-game.NowMs/1000d);
        Drag(1190,70);
        Assert.AreEqual(0,game.Remaining(Side.Player,SpellKind.Barrier));
        Click(35,32);
        Click(584,324);
        Assert.AreEqual(85,team.Soldiers.Values.Single().TotalShield);
        Click(1230,30);
        ui.AdvanceGame(25);
        Assert.AreEqual(24000,game.Remaining(Side.Player,SpellKind.Barrier));
        Click(610,433);
        Click(760,430);
        Assert.IsNull(ui.CurrentMatch);
        Click(865,650);
        Click(1100,650);
        Assert.AreNotSame(game,ui.CurrentMatch);
        Assert.IsFalse(ui.CurrentMatch.Owns(Side.Player,SpellKind.Barrier));
        Assert.IsEmpty(ui.CurrentMatch.GetSide(Side.Player).Statues);
        yield return null;
    }
}
}
