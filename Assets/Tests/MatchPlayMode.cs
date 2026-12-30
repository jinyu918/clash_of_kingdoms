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
    public void MatchSpeedPreservesPartialStepsAndCyclesBackToNormal()
    {
        var game=StartGame(1280);
        ui.AdvanceGame(.010);
        Assert.AreEqual(0,game.NowMs);
        Click(1210,80);
        ui.AdvanceGame(.010);
        Assert.AreEqual(25,game.NowMs);
        Click(1210,80);
        ui.AdvanceGame(.025);
        Assert.AreEqual(125,game.NowMs);
        Click(1210,80);
        ui.AdvanceGame(.020);
        Assert.AreEqual(150,game.NowMs);
    }

    [Test]
    public void LegacyAudioSettingsKeepMasterAndSaveSeparateMixLevels()
    {
        string file=Path.Combine(Application.temporaryCachePath,System.Guid.NewGuid()+".txt");
        var store=new SettingsStore(file);
        try
        {
            File.WriteAllText(file,"0.625|False|True|False|1280|720");
            ui.LoadSettings(store);
            var original=UserSettings.Default with { Volume=.625 };
            Assert.AreEqual(original,store.Load());
            viewport=new Vector2(1280,720);
            Click(320,496);
            Click(333,337);
            Click(333,391);
            Click(333,391);
            for (int i=0;i<10;i++) Click(333,445);
            Assert.AreEqual(original,store.Load());
            Click(640,530);
            Assert.AreEqual(original with { BattleVolume=90,MusicVolume=80,NoticeVolume=0 },store.Load());
            Assert.IsFalse(store.Save(original with { MusicVolume=101 },out _));
        }
        finally { File.Delete(file); }
    }

    [Test]
    public void CrowdMixSeparatesVolleyAndImpactAndResetsLimitsAtWaveStart()
    {
        var game=StartGame(1280);
        var army=game.GetSide(Side.Player);
        army.Gold=5000;
        for (int row=1;row<=3;row++)
        for (int col=1;col<=3;col++)
            Assert.IsTrue(game.Build(Side.Player,"H3",new Cell(row,col),out _));
        game.Advance(RuleConfig.PreparationMs);
        var host=new GameObject();
        float saved=AudioListener.volume;
        try
        {
            AudioListener.volume=1;
            var audio=new BattleSounds(host);
            var sources=host.GetComponents<AudioSource>();
            var attacker=army.Soldiers.Values.First();
            audio.Update(game);
            audio.Launch("H4",-1);
            audio.Launch("H4",640);
            Assert.AreEqual(.5f*.12f*.12f,sources.Single(s=>s.clip?.name=="volley").volume,.0001f);
            audio.Impact(attacker,640);
            Assert.AreEqual(.5f*.36f*.12f,sources.Single(s=>s.clip?.name=="clash2").volume,.0001f);
            audio.Launch("H5",640);
            Assert.IsFalse(sources.Any(s=>s.clip?.name=="fire"));
            audio.SetClock(2,RuleConfig.RoundMs);
            audio.Launch("H5",640);
            Assert.IsTrue(sources.Any(s=>s.clip?.name=="fire"));
            audio.Clear();
            audio.Configure(UserSettings.Default with { BattleVolume=0 });
            audio.Launch("H6",640);
            Assert.IsFalse(sources.Any(s=>s.clip?.name=="gun"));
        }
        finally
        {
            AudioListener.volume=saved;
            Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void WaveClockOnlyTicksOncePerSecondAndResetsOnRestart()
    {
        var host=new GameObject();
        try
        {
            var audio=new BattleSounds(host);
            Assert.IsNull(audio.SetClock(0,3001));
            foreach (int ms in new[]{3000,2000,1000})
            {
                Assert.AreEqual("Tick",audio.SetClock(0,ms));
                Assert.IsNull(audio.SetClock(0,ms-25));
            }
            Assert.AreEqual("Wave",audio.SetClock(1,RuleConfig.RoundMs));
            Assert.IsNull(audio.SetClock(1,RuleConfig.RoundMs));
            Assert.AreEqual("Tick",audio.SetClock(1,2975));
            audio.Clear();
            Assert.IsNull(audio.SetClock(0,RuleConfig.PreparationMs));
            Assert.AreEqual("Tick",audio.SetClock(0,3000));
        }
        finally { Object.DestroyImmediate(host); }
    }

    [Test]
    public void MusicAndNoticesFollowTheMatchClockThroughPauseAndDoubleSpeed()
    {
        var game=StartGame(1280);
        var sources=ui.GetComponents<AudioSource>();
        var music=sources.Single(s=>s.loop);
        Assert.AreEqual("Meadow",music.clip.name);
        Assert.AreEqual(48,music.clip.length,.05f);
        ui.AdvanceGame(32);
        var notice=sources.Single(s=>s.clip!=null && s.clip.name=="Tick");
        Assert.AreEqual(3000,game.UntilBoundary);
        Click(1230,30);
        ui.AdvanceGame(4);
        Assert.AreEqual(3000,game.UntilBoundary);
        Assert.IsFalse(music.isPlaying);
        Click(570,230);
        Click(1210,80);
        ui.AdvanceGame(1.5);
        Assert.AreEqual(1,game.Wave);
        Assert.AreEqual("Wave",notice.clip.name);
        ui.AdvanceGame(12);
        Assert.AreEqual("Tick",notice.clip.name);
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
            Click(720,390);
            Click(720,337);
            Assert.AreEqual(UserSettings.Default with { Fullscreen=true },settings.Load());
            Click(640,530);
            Assert.IsTrue(settings.Load().Fullscreen);
            Assert.AreEqual(UserSettings.Default.Volume,settings.Load().Volume);
            Assert.IsFalse(settings.Load().ShowDamage);

            ui.LoadSettings(settings);
            var game=StartGame(1920);
            Click(1190,30);
            Click(720,337);
            Assert.IsFalse(settings.Load().Fullscreen);
            Assert.AreEqual(UserSettings.Default.Volume,settings.Load().Volume);
            Assert.IsFalse(settings.Load().ShowDamage);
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
        double step=(side==Side.Player?1:-1)*BattlefieldLayout.PixelsPerUnit*soldier.Definition.Speed/10;
        int travelMs=(int)System.Math.Ceiling((BattlefieldLayout.Span-BattlefieldLayout.Gate-256)*100/System.Math.Abs(step));
        for (int i=1;i*100<travelMs;i++)
        {
            game.Advance(100);
            float current=ForgeMap.X(soldier.Position.X);
            Assert.AreEqual(start+i*step,current,.001,$"after {i*100} ms");
        }
        game.Advance((travelMs-1)%100);
        Assert.IsEmpty(game.CombatEvents);
        game.Advance(1);
        Assert.IsTrue(game.CombatEvents.Single().Breach);
        Assert.IsEmpty(game.GetSide(side).Soldiers);
    }

    [Test]
    public void KnightRunsBeforeTheLanceImpact()
    {
        var game=StartGame(1280);
        game.SetDeckForTest(Side.Computer,new[]{"H2"});
        Assert.IsTrue(game.Build(Side.Player,"H3",new Cell(3,8),out _));
        Assert.IsTrue(game.Build(Side.Computer,"H2",new Cell(3,8),out _));
        game.Advance(RuleConfig.PreparationMs);
        var knight=game.GetSide(Side.Player).Soldiers.Values.Single();
        var target=game.GetSide(Side.Computer).Soldiers.Values.Single();
        knight.Position=new Vec2(4,3);
        target.Position=new Vec2(7,3);
        var events=new System.Collections.Generic.List<PassiveEvent>();
        game.PassiveTriggered+=(_,kind,source,_)=>{ if (source==knight) events.Add(kind); };
        game.Advance(125);
        Assert.That(knight.Position.X,Is.InRange(4.5,6.5));
        Assert.AreEqual(target.MaxHp,target.Hp);
        CollectionAssert.AreEqual(new[]{PassiveEvent.Charge},events);
        var art=new ForgeUnits();
        var form=art["H3"];
        Assert.AreEqual(form.move,KingdomsDemo.Pose(form,knight,target,game.NowMs).clip);
        art.ReleaseSheets();
        game.Advance(150);
        Assert.IsNull(knight.DashTarget);
        Assert.Less(target.Hp,target.MaxHp);
        CollectionAssert.AreEqual(new[]{PassiveEvent.Charge,PassiveEvent.BurstStrike},events);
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
        double pace=BattlefieldLayout.PixelsPerUnit*soldier.Definition.Speed;
        Assert.AreEqual(968+2*2.5*pace,ForgeMap.X(soldier.Position.X),.001);
        game.Advance(1000);
        Assert.AreEqual(968+6*pace,ForgeMap.X(soldier.Position.X),.001);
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

    [UnityTest]
    public IEnumerator PassiveEffectsFollowActualHitsAndBleedTicks()
    {
        var game=StartGame(1280);
        game.SetDeckForTest(Side.Player,new[]{"O3"});
        game.SetDeckForTest(Side.Computer,new[]{"H1"});
        Assert.IsTrue(game.Build(Side.Player,"O3",new Cell(3,7),out _));
        Assert.IsTrue(game.Build(Side.Computer,"H1",new Cell(3,7),out _));
        game.Advance(RuleConfig.PreparationMs);
        var attacker=game.GetSide(Side.Player).Soldiers.Values.Single();
        var target=game.GetSide(Side.Computer).Soldiers.Values.Single();
        attacker.Position=new Vec2(5,3);
        target.Position=new Vec2(5.2,3);
        target.NextAttackMs=long.MaxValue;
        var events=new System.Collections.Generic.List<(long time,PassiveEvent kind,long id)>();
        game.PassiveTriggered+=(at,kind,source,victim)=>events.Add((at,kind,victim.Id));
        game.Advance(25);
        attacker.NextAttackMs=long.MaxValue;
        long hit=game.NowMs;
        CollectionAssert.AreEqual(new[]{(hit,PassiveEvent.Shield,target.Id),(hit,PassiveEvent.Wound,target.Id)},events);
        yield return null;
        game.Advance(hit+1000-game.NowMs);
        Assert.AreEqual((hit+1000,PassiveEvent.Bleed,target.Id),events[2]);
        yield return null;
        Assert.AreEqual(1,events.Count(e=>e.kind==PassiveEvent.Wound));
        Assert.AreEqual(1,events.Count(e=>e.kind==PassiveEvent.Bleed));
    }

    [Test]
    public void PassiveSheetsMatchTheCatalogAndWolfAnimationFrames()
    {
        var fx=new ForgeFx();
        var rules=Resources.Load<GameRules>("GameRules").Load();
        foreach (var id in rules.Units.Keys)
            Assert.IsTrue(id=="E4" ? fx.Duration("E_Bud")>0 : fx.Clips.Any(c=>c.key.StartsWith(id+"_")),id);
        foreach (var c in fx.Clips)
        {
            var sheet=Resources.Load<Texture2D>("ForgeFX/"+c.key);
            Assert.IsNotNull(sheet,c.key);
            Assert.AreEqual(c.cols*c.w,sheet.width,c.key);
            Assert.AreEqual((c.n+c.cols-1)/c.cols*c.h,sheet.height,c.key);
            Assert.AreEqual(FilterMode.Point,sheet.filterMode,c.key);
            Assert.AreEqual(1,sheet.mipmapCount,c.key);
            var last=c.UV(c.n-1);
            Assert.AreEqual((c.n-1)%c.cols*c.w,Mathf.RoundToInt(last.x*sheet.width),c.key);
            Assert.AreEqual(0,Mathf.RoundToInt(last.y*sheet.height),c.key);
        }
        var wolf=new ForgeUnits()["O1"];
        foreach (var (action,clip) in new[]{("Idle",wolf.idle),("Move",wolf.move),("Attack",wolf.attack)})
        for (int facing=0;facing<8;facing++)
        for (int frame=0;frame<clip.frames;frame++)
        {
            var pose=fx.Pose(action,facing,frame);
            Assert.AreEqual(2,pose.chest.Length);
            Assert.AreEqual(action=="Attack" && frame>=4 && frame<=7?9:0,pose.tips.Length,pose.key);
        }
    }

    [UnityTest]
    public IEnumerator EvolvedVolleyUsesTheEnemiesHitInBattle()
    {
        var game=StartGame(1280);
        game.SetDeckForTest(Side.Player,new[]{"H4"});
        game.SetDeckForTest(Side.Computer,new[]{"H1"});
        var army=game.GetSide(Side.Player);
        army.Gold=5000;
        var cell=new Cell(3,8);
        Assert.IsTrue(game.Build(Side.Player,"H4",cell,out var error),error);
        for (int tier=1;tier<=3;tier++)
            Assert.IsTrue(game.Evolve(Side.Player,army.Statues[cell].Id,"H4-B",tier,out error),error);
        for (int row=3;row<=4;row++)
            Assert.IsTrue(game.Build(Side.Computer,"H1",new Cell(row,8),out error),error);
        game.Advance(RuleConfig.PreparationMs);
        var archer=army.Soldiers.Values.Single();
        archer.Position=new Vec2(4,3);
        var enemies=game.GetSide(Side.Computer).Soldiers.Values.ToArray();
        for (int i=0;i<enemies.Length;i++) enemies[i].Position=new Vec2(5+i*.3,3);
        SoldierState[] hit=null;
        game.SkillCast+=(_,id,source,targets,_)=>
        {
            if (source==archer && id=="H4-B3") hit=targets.ToArray();
        };
        game.Advance(100);
        CollectionAssert.AreEquivalent(enemies,hit);
        yield return null;
        yield return null;
    }

    [Test]
    public void EvolutionFormsAndSkillsResolveFromBattleRules()
    {
        var rules=Resources.Load<GameRules>("GameRules").Load();
        var art=new ForgeUnits();
        var fx=new ForgeFx();
        foreach (var unit in rules.Units.Values)
        foreach (var route in rules.Evolutions[unit.Id])
        {
            var soldier=new SoldierState(1,Side.Player,1,unit,new Vec2(5,3),245,20)
                { Route=route,Tier=route.Tiers.Count };
            var form=art.For(soldier);
            Assert.AreEqual(route.Id,form.id);
            var sheet=form.Sheet;
            Assert.IsNotNull(sheet,route.Id);
            foreach (var clip in new[]{form.idle,form.move,form.attack,form.death,form.ready,form.transform})
            {
                if (clip.frames==0) continue;
                var uv=clip.UV(sheet,7,clip.frames-1);
                Assert.GreaterOrEqual(uv.y,-.00001f,route.Id);
                Assert.LessOrEqual(uv.xMax,1.00001f,route.Id);
            }
            art.ReleaseSheets();
            Assert.AreEqual(art[unit.Id].shot.frames>0,form.shot.frames>0,route.Id);
            foreach (var tier in route.Tiers.Where(t=>t.CooldownMs>0))
            {
                var cues=fx.Route(tier.Id);
                Assert.IsNotEmpty(cues,tier.Id);
                foreach (var cue in cues) Assert.Greater(fx.Duration(cue.key),0,tier.Id);
            }
            if (unit.Id=="E6")
            {
                soldier.BearForm=true;
                soldier.TransformedAt=1000;
                Assert.AreSame(form,art.DisplayForm(soldier,1333));
                var bear=art.DisplayForm(soldier,1334);
                Assert.AreEqual(route.Id+"_Bear",bear.id);
                Assert.IsNotNull(bear.Sheet);
                art.ReleaseSheets();
            }
        }
        Assert.IsNotNull(art["Guard"].Sheet);
        art.ReleaseSheets();
        Assert.AreEqual(9,art["E6-A_Bear"].impact);
        Assert.AreEqual("H_Fan",fx.Route("H4-B3")[0].key);
        Assert.AreEqual("H_String",fx.Route("H4-B2")[0].key);
    }

    [Test]
    public void BattleProfilesMatchLiveFormsAndSkillIds()
    {
        var art=new ForgeUnits();
        var rules=Resources.Load<GameRules>("GameRules").Load();
        Assert.IsNotNull(Resources.Load<Texture2D>("Art/Units/Contact"));
        Assert.AreEqual(1,Object.FindObjectsOfType<AudioListener>().Length);
        var audio=Resources.LoadAll<AudioClip>("ForgeAudio").ToDictionary(c=>c.name);
        Assert.AreEqual("H2A2",BattleSounds.CueId("H1-A2"));
        Assert.AreEqual("H4B2",BattleSounds.CueId("H4-B3"));
        foreach (var unit in rules.Units.Values)
        {
            Assert.IsTrue(audio.ContainsKey(unit.Id));
            foreach (var tier in rules.Evolutions[unit.Id].SelectMany(r=>r.Tiers))
                Assert.IsTrue(audio.ContainsKey(BattleSounds.CueId(tier.Id)),tier.Id);
            foreach (var id in new[]{unit.Id,unit.Id+"-A",unit.Id+"-B"})
            {
                var form=art[id];
                if (unit.Range==RangeClass.Ranged)
                {
                    Assert.AreEqual(unit.Id,form.flight.id);
                    var start=new Vector2(321,135);
                    var end=new Vector2(70,240);
                    Assert.AreEqual(start,form.flight.Sample(start,end,0,out _));
                    Assert.AreEqual(end,form.flight.Sample(start,end,1,out _));
                    continue;
                }
                Assert.AreEqual(form.impact,form.contact.impact,id);
                Assert.AreEqual(8,form.contact.points.Length,id);
                if (unit.Id=="E6") Assert.AreEqual(art[id+"_Bear"].impact,art[id+"_Bear"].contact.impact);
            }
        }
    }

    [Test]
    public void ContactAndFlightUseMapPixelsAndPreserveTiming()
    {
        var art=new ForgeUnits();
        var tip=art["H1"].contact;
        var delta=new Vector2(100,0);
        Assert.AreEqual(Vector2.zero,tip.Offset(0,0,delta,16,22,false));
        Assert.AreEqual(36,tip.Offset(0,tip.impact,delta,16,22,false).x);
        Assert.AreEqual(16,tip.Offset(0,tip.impact,delta,16,22,true).x);
        Assert.AreEqual(-16,tip.Offset(4,tip.impact,-delta,16,22,true).x);
        var spear=art["O5"].flight;
        Assert.AreEqual(new Vector2(200,-40),spear.Sample(Vector2.zero,delta*4,.5f,out var tangent));
        Assert.AreEqual(0,tangent.y);
        var unit=Resources.Load<GameRules>("GameRules").Load().Units["H1"];
        var soldier=new SoldierState(1,Side.Player,1,unit,new Vec2(5,3),230,12) { Moving=true };
        int first=KingdomsDemo.Pose(art["H1"],soldier,null,1000).frame;
        Assert.AreEqual(first,KingdomsDemo.Pose(art["H1"],soldier,null,1100).frame);
        soldier.WalkPixels=16;
        Assert.AreNotEqual(first,KingdomsDemo.Pose(art["H1"],soldier,null,1100).frame);
    }

    [Test]
    public void UnitSheetsCoverAllFormsDirectionsAndProjectiles()
    {
        var rules=Resources.Load<GameRules>("GameRules").Load();
        var art=new ForgeUnits();
        int poses=0;
        foreach (var id in rules.Units.Keys.Append("E6_Bear"))
        {
            var form=art[id];
            var sheet=form.Sheet;
            Assert.AreEqual(FilterMode.Point,sheet.filterMode,id);
            Assert.AreEqual(1,sheet.mipmapCount,id);
            Assert.AreEqual(24,form.idle.frames,id);
            Assert.AreEqual(24,form.death.frames,id);
            Assert.AreEqual(id[0]=='O'?0:8,form.ready.frames,id);
            Assert.AreEqual(id=="E6"?10:0,form.transform.frames,id);
            Assert.Less(form.impact,form.attack.frames,id);
            foreach (var clip in new[] { form.idle,form.move,form.ready,form.attack,form.transform,form.death })
            {
                if (clip.frames==0) continue;
                poses+=8*clip.frames;
                int columns=sheet.width/clip.width;
                for (int direction=0;direction<8;direction++)
                for (int frame=0;frame<clip.frames;frame++)
                {
                    var uv=clip.UV(sheet,direction,frame);
                    int x=Mathf.RoundToInt(uv.x*sheet.width);
                    int y=Mathf.RoundToInt((1-uv.yMax)*sheet.height);
                    if (x<0 || y<clip.top || x+clip.width>sheet.width || y+clip.height>sheet.height ||
                        x%clip.width!=0 || (y-clip.top)%clip.height!=0 ||
                        (y-clip.top)/clip.height*columns+x/clip.width!=direction*clip.frames+frame)
                        Assert.Fail($"{id} direction {direction} frame {frame} maps to {uv}");
                }
            }
            bool ranged=id!="E6_Bear" && rules.Units[id].Range==RangeClass.Ranged;
            Assert.AreEqual(ranged,form.shot.frames>0,id);
            if (ranged) Assert.AreEqual(8,form.shot.offsets.Length,id);
        }
        Assert.AreEqual(15976,poses);
        Assert.AreEqual(8,art.Link.frames);
        art.ReleaseSheets();
    }

    [Test]
    public void SkillNamesClearNearbyUnitsAndHideWhenCrowded()
    {
        var anchor=new Vector2(620,260);
        var occupied=new System.Collections.Generic.List<Rect> { new(590,248,60,75) };
        var first=KingdomsDemo.PlaceSkillName(occupied,anchor).Value;
        Assert.LessOrEqual(first.yMax+4,occupied[0].y);
        occupied.Add(first);
        var second=KingdomsDemo.PlaceSkillName(occupied,anchor).Value;
        Assert.LessOrEqual(second.yMax+4,first.y);
        occupied.Add(second);
        Assert.IsNull(KingdomsDemo.PlaceSkillName(occupied,anchor));
        Assert.IsNull(KingdomsDemo.PlaceSkillName(occupied,new Vector2(620,140)));
    }

    [Test]
    public void HealthBarsStayAboveSoldiersAndHideWhenThereIsNoRoom()
    {
        var anchor=new Vector2(620,210);
        var occupied=new System.Collections.Generic.List<Rect> { new(595,218,50,60) };
        var first=KingdomsDemo.PlaceBar(occupied,anchor,false).Value;
        Assert.AreEqual(anchor.y,first.y);
        occupied.Add(first);
        var second=KingdomsDemo.PlaceBar(occupied,anchor,false).Value;
        Assert.Less(second.yMax,first.y);
        occupied.Add(new Rect(600,180,40,20));
        Assert.IsNull(KingdomsDemo.PlaceBar(occupied,anchor,true));
        occupied.Remove(first);
        Assert.AreEqual(first,KingdomsDemo.PlaceBar(occupied,anchor,false));
    }

    [Test]
    public void DruidPlaysAllTenTransformFramesBeforeSwitchingToBear()
    {
        var art=new ForgeUnits();
        var rules=Resources.Load<GameRules>("GameRules").Load();
        var druid=new SoldierState(1,Side.Player,1,rules.Units["E6"],new Vec2(5,3),245,20)
            { BearForm=true, TransformedAt=1000, Moving=true, PreviousPosition=new Vec2(4,3) };
        for (int i=0;i<10;i++)
        {
            long time=1000+(i*1000+29)/30;
            var form=art.DisplayForm(druid,time);
            Assert.AreSame(art["E6"],form);
            var pose=KingdomsDemo.Pose(form,druid,null,time);
            Assert.AreEqual(form.transform,pose.clip);
            Assert.AreEqual(i,pose.frame);
        }
        Assert.AreSame(art["E6"],art.DisplayForm(druid,1333));
        var bear=art.DisplayForm(druid,1334);
        Assert.AreSame(art["E6_Bear"],bear);
        Assert.AreEqual(bear.move,KingdomsDemo.Pose(bear,druid,null,1334).clip);
    }

    [Test]
    public void GriffinFacesTheTargetAndReleasesLightningOnTheImpactFrame()
    {
        var rules=Resources.Load<GameRules>("GameRules").Load();
        var art=new ForgeUnits();
        var form=art["H7"];
        var rider=new SoldierState(1,Side.Computer,1,rules.Units["H7"],new Vec2(10+8d/3,3),430,28);
        var target=new SoldierState(2,Side.Player,2,rules.Units["H1"],new Vec2(10,3),230,12);
        rider.NextAttackMs=1000;
        var ready=KingdomsDemo.Pose(form,rider,target,600);
        Assert.AreEqual(form.ready,ready.clip);
        var windup=KingdomsDemo.Pose(form,rider,target,900);
        Assert.AreEqual(form.attack,windup.clip);
        Assert.Less(windup.frame,form.impact);
        rider.LastAttackMs=1000;
        rider.AttackTarget=target.Position;
        rider.NextAttackMs=2250;
        var hit=KingdomsDemo.Pose(form,rider,null,1000);
        Assert.AreEqual(form.attack,hit.clip);
        Assert.AreEqual(7,hit.frame);
        Assert.AreEqual(4,hit.facing);
        Assert.AreEqual(new Vector2(-35,-48),form.shot.offsets[hit.facing]);
        Assert.AreEqual(form.idle,KingdomsDemo.Pose(form,rider,target,1300).clip);
        Assert.AreEqual(form.idle,KingdomsDemo.Pose(form,rider,target,1850).clip);
        Assert.AreEqual(form.attack,KingdomsDemo.Pose(form,rider,target,2150).clip);
        Assert.AreEqual(44,form.aim);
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
            Assert.AreEqual("H4",team.Statues[new Cell(3,3)].UnitId);
            Assert.AreEqual("H3",team.Statues[new Cell(3,4)].UnitId);
            int afterPlacement=team.Gold;
            Assert.AreEqual(700-150-180,afterPlacement);
            Assert.AreEqual(2,team.Statues.Count);

            Send(EventType.MouseDown,1218,skipY);
            Send(EventType.MouseDrag,680,324);
            Send(EventType.MouseUp,680,324);
            Assert.AreEqual(0,PlayerPrefs.GetInt("intro"));
            Assert.AreEqual(0,ui.CameraOffset);
            Assert.AreEqual(2,team.Statues.Count);
            Click(1218,skipY);
            Assert.AreEqual(1,PlayerPrefs.GetInt("intro"),"Skip must dismiss the tutorial");
            Assert.AreEqual(afterPlacement,team.Gold);
            Assert.AreEqual(2,team.Statues.Count);
            Click(680,324);
            Assert.AreEqual(afterPlacement,team.Gold,"Skip must exit placement mode");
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
        Assert.AreEqual(700-180,team.Gold);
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
        Assert.AreEqual("H3-A",team.Statues[new Cell(3,4)].EvolutionRouteId);
        Assert.AreEqual(700-180-430,team.Gold);
        Click(790,620);
        ui.AdvanceGame(35);
        Assert.AreEqual(928,team.Soldiers.Values.Single().MaxHp);
        Click(1230,30);
        var paused=game.NowMs;
        ui.AdvanceGame(30);
        Assert.AreEqual(paused,game.NowMs);
        Click(570,230);
        ui.AdvanceGame(27);
        Assert.AreEqual(2,game.Wave);
        Assert.AreEqual(2,team.Spawned);
    }

    [Test]
    public void SpellSheetsPreserveFrameGrid()
    {
        void Check(string name,int width,int height)
        {
            var texture=Resources.Load<Texture2D>("Art/Spells/"+name);
            Assert.IsNotNull(texture,name);
            Assert.AreEqual((width,height),(texture.width,texture.height),name);
            Assert.AreEqual(FilterMode.Point,texture.filterMode,name);
            Assert.AreEqual(1,texture.mipmapCount,name);
        }
        foreach (SpellKind kind in System.Enum.GetValues(typeof(SpellKind)))
        {
            Check(kind+"Icon",50,50);
            Check(kind+"Aim",224,112);
            Check(kind+"Invalid",224,112);
            Check(kind+"Target",56,16);
            Check(kind+"Ground",896,448);
            Check(kind+"Cast",896,1024);
            Check(kind+"Sparse",896,1024);
            Check(kind+"Mark",384,576);
        }
        Check("BarrierBreak",384,192);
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
        Assert.AreEqual(700-180-130,team.Gold);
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
