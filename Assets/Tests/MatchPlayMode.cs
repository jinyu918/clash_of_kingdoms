using System.Collections;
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
        Click(290,28);
        Assert.AreEqual(0,ui.CameraOffset);
        Click(560,284);
        Assert.AreEqual("H3",team.Statues[new Cell(3,4)].UnitId);
        Click(214,640);
        Click(560,284);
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
        Click(560,284);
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
        Click(290,28);
        Click(560,284);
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
