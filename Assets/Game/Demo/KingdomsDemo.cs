#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("ClashOfKingdoms.PlayMode")]

namespace ClashOfKingdoms.Demo
{
public sealed partial class KingdomsDemo : MonoBehaviour
{
    private enum Page { Menu, Deck, Match }
    private enum Popup { None, Guide, Options, Pause, Leave, Statue, Evolve, Sell, Unit, Purchase, Report, Analytics }
    internal GameController? CurrentMatch => game;
    internal float CameraOffset => offset;
    private Page page;
    private Popup popup, back;
    private RuleConfig rules = null!;
    private GameController game = null!;
    private SideState Player => game.GetSide(Side.Player);
    private SideState Enemy => game.GetSide(Side.Computer);
    private readonly List<string> hand = new();
    private SettingsStore store = null!;
    private UserSettings options = UserSettings.Default, edit = UserSettings.Default;
    private Difficulty difficulty = Difficulty.Normal;
    private readonly string[] difficultyNames = { "简单", "普通", "困难" };
    private readonly string[] races = { "人类", "精灵", "兽族" };
    private readonly Color[] colors = { Hex("8bc5ff"), Hex("77e1af"), Hex("ff9679") };
    private Texture2D city=null!, pass=null!, sheet=null!, circle=null!;
    private Font font=null!;
    private GUIStyle label=null!;
    private Vector2 mouse;
    private bool click, interactive, tutorial, tactics;
    private float offset, toastUntil, switchTime=-1, shakeUntil;
    private int guideStep, seenEvents, reportIndex;
    private Side analyticsSide = Side.Player;
    private MatchClock matchClock=null!;
    private string status="", selected="", focus="H3", previewText="";
    private Spell? spell;
    private StatueState? moving;
    private StatueState statue=null!;
    private SoldierState person=null!;
    private EvolutionRoute path=null!;
    private long quote;
    private static readonly Color Ink=Hex("101a2b"), Panel=Hex("19283c"), Border=Hex("40536a"),
        Text=Hex("fbf1d9"), Muted=Hex("afc2d0"), Gold=Hex("ffcc77"), Mint=Hex("62edcf"), Red=Hex("ff8e79");
    private static Color Hex(string hex) { ColorUtility.TryParseHtmlString("#"+hex,out var c); return c; }
    private static Color Fade(Color c,float alpha) => new(c.r,c.g,c.b,alpha);
    private static Color Team(Side side) => side==Side.Player ? Blue : Vermilion;
    private static int Race(string id) => "HEO".IndexOf(id[0]);
    private static string Range(UnitDefinition u) => (u.Range==RangeClass.Melee ? "近战" : "远程")+(u.Flying ? "飞行" : "");
    private static string AttackName(UnitDefinition u) => u.AttackType switch { AttackType.Normal=>"普通", AttackType.Magic=>"魔法", _=>"穿刺" };
    private static string ArmorName(UnitDefinition u) => u.ArmorType switch { ArmorType.Light=>"轻甲", ArmorType.Heavy=>"重甲", _=>"中甲" };
    private static string AttackRange(UnitDefinition u) => u.Range==RangeClass.Ranged ? $"射程 {u.Reach:0.##}" :
        u.Id=="E2" ? "长枪近战" : "贴身近战";
    private static string Stats(UnitDefinition u) => $"生命 {u.MaxHp}    {AttackName(u)} {u.Attack}    {ArmorName(u)} {u.Armor}    攻速 {u.AttacksPerSecond:0.##}    {AttackRange(u)}";
    private static string Formations(IReadOnlyList<string> names) => names.Count==0 ? "无共鸣" :
        string.Join(" · ",names.Select(x=>x=="Cover" ? "掩护" : x=="Volley" ? "齐射" : "铁壁"));

    private void Awake()
    {
        rules=Resources.Load<GameRules>("GameRules").Load();
        city=Resources.Load<Texture2D>("Art/Citadel");
        sheet=Resources.Load<Texture2D>("Art/Legion");
        pass=Resources.Load<Texture2D>("Art/Pass");
        unitArt=new ForgeUnits();
        fx=new ForgeFx();
        if (!TryGetComponent<AudioListener>(out _)) gameObject.AddComponent<AudioListener>();
        sounds=new BattleSounds(gameObject);
        LoadMap();
        LoadSpellArt();
        LoadHud();
        circle=Resources.Load<Texture2D>("Art/Circle");
        font=Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI","Microsoft YaHei","SimHei","Arial" },20);
        LoadSettings(new SettingsStore());
        tutorial=PlayerPrefs.GetInt("intro",0)==0;
        Application.targetFrameRate=120;
        QualitySettings.vSyncCount=0;
        if (Environment.GetCommandLineArgs().Contains("-kingdomBenchmark")) StartCoroutine(Benchmark());
    }

    internal void LoadSettings(SettingsStore source)
    {
        store=source;
        options=store.Load();
        ApplySettings();
    }

    private void ApplySettings()
    {
        AudioListener.volume=(float)options.Volume;
        sounds.Configure(options);
        if (Application.isEditor) return;
        if (options.Fullscreen)
        {
            var display=Screen.mainWindowDisplayInfo;
            Screen.SetResolution(display.width,display.height,FullScreenMode.FullScreenWindow);
        }
        else
        {
            bool leavingFullscreen=Screen.fullScreen;
            Screen.SetResolution(options.Width,options.Height,FullScreenMode.Windowed);
            if (leavingFullscreen) StartCoroutine(RestoreWindowSize());
        }
    }

    private System.Collections.IEnumerator RestoreWindowSize()
    {
        // Windows can restore the desktop size one frame after Unity reports the requested window size.
        yield return null;
        yield return null;
        if (!options.Fullscreen && (Screen.width!=options.Width || Screen.height!=options.Height))
            Screen.SetResolution(options.Width,options.Height,FullScreenMode.Windowed);
    }

    private void ToggleFullscreen()
    {
        var next=options with { Fullscreen=!options.Fullscreen };
        if (!store.Save(next,out var message)) { Notify(message); return; }
        options=next;
        if (popup==Popup.Options) edit=edit with { Fullscreen=next.Fullscreen };
        ApplySettings();
        tutorialPressed=down=dragging=false;
    }

    private void NewDeck()
    {
        page=Page.Deck;
        popup=Popup.None;
        hand.Clear();
        focus="H3";
        status="";
        game=null!;
        unitArt.ReleaseSheets();
        fallen.Clear();
        ClearEffects();
        visible.Clear();
        nearUnits.Clear();
        preview=null!;
        person=null!;
        statue=null!;
        ClearSelection();
    }
    private void Begin()
    {
        game=new GameController(rules);
        if (!game.ConfirmDeck(hand,difficulty,out var error)) { Notify(error); return; }
        game.SoldierKilled+=(time,unit)=>
        {
            kings.Remove(unit.Id);
            shieldStarts.Remove(unit.Id);
            markStarts.Remove(unit.Id);
            fallen.Add((unit,time,Facing(unit.Position,unit.LastAttacker?.Position ?? unit.Position,unit.Side)));
        };
        ClearEffects();
        game.PassiveTriggered+=OnPassive;
        game.SkillCast+=OnSkillCast;
        game.SpellCast+=OnSpellCast;
        game.LightningJump+=(at,from,to)=>Chain("H7_Link",at,from,to,67);
        game.ShotFired+=OnShot;
        game.BasicImpact+=(source,target)=>sounds.Impact(source,MapX(target.Position.X));
        page=Page.Match;
        offset=0;
        portalAlpha[0]=portalAlpha[1]=1;
        matchClock=new MatchClock();
        seenEvents=0;
        guideStep=0;
        tactics=false;
        status="";
        switchTime=-1;
        tutorialPressed=dragging=down=false;
        preview=game.Preview(Side.Player);
    }
    private void ClearSelection()
    {
        moving=null;
        spell=null;
        selected="";
        previewText="";
        lastCell=null;
        if (page==Page.Match && game!=null) preview=game.Preview(Side.Player);
    }
    private void Notify(string message)
    {
        status=message;
        toastUntil=Time.unscaledTime+2.8f;
    }
    private void Cancel()
    {
        if (popup!=Popup.None)
        {
            popup=popup switch
            {
                Popup.Sell or Popup.Evolve=>Popup.Statue,
                Popup.Leave=>Popup.Pause,
                Popup.Options or Popup.Guide=>back,
                _=>Popup.None
            };
        }
        else if (page==Page.Deck) page=Page.Menu;
        else if (page==Page.Match && game.Report==null)
        {
            if (selected!="" || moving!=null || spell!=null) ClearSelection();
            else popup=Popup.Pause;
        }
        tutorialPressed=down=dragging=false;
    }
    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F11) ||
            (Input.GetKeyDown(KeyCode.Return) && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))))
            ToggleFullscreen();
        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)) Cancel();
        AdvanceGame(Time.deltaTime);
    }
    internal void AdvanceGame(double seconds)
    {
        if (page!=Page.Match || game.Report!=null) return;
        if (popup is Popup.Pause or Popup.Leave or Popup.Options or Popup.Guide or Popup.Report or Popup.Analytics)
        {
            sounds.Pause();
            return;
        }
        sounds.Resume();
        matchClock.Advance(game,seconds,difficulty);
        if (game.Report==null) sounds.Update(game);
        if (popup==Popup.Unit && !person.Alive) { popup=Popup.None; person=null!; Notify("该士兵已离场"); }
        if (moving!=null && moving.HasSpawned) { ClearSelection(); Notify("已首次出兵，石像位置锁定"); }
        if (popup==Popup.Sell && statue.QuoteVersion!=quote)
        {
            popup=Popup.Statue;
            Notify("已首次出兵，退款变为半价，请重新确认");
        }
        for (;seenEvents<game.CombatEvents.Count;seenEvents++)
        {
            var e=game.CombatEvents[seenEvents];
            if (!e.Breach) continue;
            int loss=Economy.BreachDamage(e.UnitId);
            Notify(e.Side==Side.Player ? $"我军突破右门    敌方生命 −{loss}  →" : $"←  左门失守    我方生命 −{loss}");
            if (options.ScreenShake) shakeUntil=Time.unscaledTime+.2f;
        }
        if (game.Report!=null) { sounds.Clear(); popup=Popup.None; status=""; }
    }

    private void OnGUI()
    {
        var e=Event.current;
        if (e.type is not (EventType.Repaint or EventType.MouseDown or EventType.MouseUp or EventType.MouseDrag)) return;
        ProcessEvent(e.type,e.button,e.mousePosition,new Vector2(Screen.width,Screen.height));
    }

    private bool repaint;
    internal void ProcessEvent(EventType type,int button,Vector2 point,Vector2 viewport)
    {
        float scale=Mathf.Min(viewport.x/1280f,viewport.y/720f);
        if (scale<=0) return;
        var origin=(viewport-new Vector2(1280,720)*scale)/2;
        mouse=(point-origin)/scale;
        repaint=type==EventType.Repaint;
        if (!repaint)
        {
            click=type==EventType.MouseUp && button==0;
            DrawPage(type,button);
            return;
        }
        click=false;
        var previous=GUI.matrix;
        GUI.matrix=Matrix4x4.TRS(origin,Quaternion.identity,new Vector3(scale,scale,1));
        label ??= new GUIStyle(GUI.skin.label) { font=font, padding=new RectOffset(), richText=false,
            clipping=TextClipping.Clip, wordWrap=true };
        DrawPage(type,button);
        GUI.matrix=previous;
    }

    private void DrawPage(EventType type,int button)
    {
        interactive=popup==Popup.None;
        if (page==Page.Match && game.Report==null)
        {
            if (interactive && button==0 && !repaint)
            {
                if (HandleTutorialButton(type)) return;
                HandleMap(type);
            }
            DrawBattle();
        }
        else
        {
            if (repaint)
            {
                if (page==Page.Match) DrawLandscape();
                else GUI.DrawTexture(new Rect(0,0,1280,720),city);
            }
            if (page==Page.Menu) Menu();
            else if (page==Page.Deck) Deck();
            else Results();
        }
        if (popup!=Popup.None)
        {
            interactive=true;
            Box(0,0,1280,720,page==Page.Match?Fade(Pitch,.59f):Fade(Ink,.76f));
            Dialog();
        }
        if (Time.unscaledTime<toastUntil && status!="" && (page!=Page.Match || popup!=Popup.None))
        {
            if (page==Page.Match) Plaque(397,12,486,38);
            else Frame(397,12,486,38,Ink,Gold);
            Center(397,12,486,38,status,16,Gold);
        }
    }

    private void Box(float x,float y,float w,float h,Color color)
    {
        if (!repaint || w<=0 || h<=0) return;
        GUI.color=color;
        GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
        GUI.color=Color.white;
    }
    private void Frame(float x,float y,float w,float h,Color bg,Color edge)
    {
        Box(x,y,w,h,edge);
        Box(x+1,y+1,w-2,h-2,bg);
    }
    private void Write(float x,float y,float w,float h,string text,int size,Color color,TextAnchor align=TextAnchor.MiddleLeft,bool bold=false)
    {
        if (!repaint) return;
        label.alignment=align;
        label.fontSize=size;
        label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        label.normal.textColor=color;
        GUI.Label(new Rect(x,y,w,h),text,label);
    }
    private void Center(float x,float y,float w,float h,string text,int size,Color color,bool bold=false)
        => Write(x,y,w,h,text,size,color,TextAnchor.MiddleCenter,bold);
    private bool Over(float x,float y,float w,float h) => interactive && new Rect(x,y,w,h).Contains(mouse);
    private bool Tap(float x,float y,float w,float h)
    {
        if (!click || !Over(x,y,w,h)) return false;
        click=false;
        return true;
    }
    private bool Button(float x,float y,float w,float h,string text,bool primary=false,bool enabled=true,int size=17)
    {
        bool hover=enabled && Over(x,y,w,h);
        if (page==Page.Match)
        {
            Plaque(x,y,w,h,!enabled?Trim.Plain:primary?Trim.Gold:hover?Trim.Active:Trim.Blue);
            if (!enabled) Box(x+5,y+5,w-10,h-13,Fade(Pitch,.48f));
            if (primary && hover) Box(x+7,y+6,w-14,h-16,Fade(Ivory,.21f));
            Center(x+3,y-2,w-6,h,text,size,!enabled?Steel:primary?Pitch:Ivory,primary);
            return enabled && Tap(x,y,w,h);
        }
        Color face=!enabled ? Ink : primary ? (hover ? Text : Gold) : (hover ? Border : Panel);
        Frame(x,y,w,h,face,!enabled ? Border : primary || hover ? Gold : Border);
        if (primary && enabled) Box(x+2,y+h-4,w-4,3,Hex("ca8949"));
        Center(x,y,w,h,text,size,!enabled ? Fade(Muted,.52f) : primary ? Ink : Text,primary);
        return enabled && Tap(x,y,w,h);
    }
    private void Icon(int column,float x,float y,float size)
    {
        if (!repaint) return;
        if (column<spellArt.Length)
        {
            GUI.DrawTexture(new Rect(x,y,size,size),spellArt[column].Icon);
            return;
        }
        GUI.DrawTextureWithTexCoords(new Rect(x,y,size,size),sheet,
            new Rect(column/7f,0,1f/7f,.25f));
    }
    private void Unit(string id,float x,float y,float size)
    {
        if (repaint) unitArt.DrawPortrait(id,new Rect(x,y,size,size));
    }
}
}
