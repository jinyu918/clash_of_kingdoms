#nullable enable
using System.Collections.Generic;
using UnityEngine;
using static ClashOfKingdoms.BattlefieldLayout;

namespace ClashOfKingdoms.Demo
{
public sealed partial class KingdomsDemo
{
    private sealed class SpellArt
    {
        public readonly Texture2D Icon, Aim, Invalid, Target, Ground, Cast, Sparse, Mark;

        public SpellArt(SpellKind kind)
        {
            Texture2D Load(string part)=>Resources.Load<Texture2D>("Art/Spells/"+kind+part);
            Icon=Load("Icon");
            Aim=Load("Aim");
            Invalid=Load("Invalid");
            Target=Load("Target");
            Ground=Load("Ground");
            Cast=Load("Cast");
            Sparse=Load("Sparse");
            Mark=Load("Mark");
        }
    }

    private SpellArt[] spellArt=null!;
    private Texture2D barrierBreak=null!;
    private readonly List<(SpellArt art,Vec2 center,long at,bool sparse)> spellBursts=new();
    private readonly List<(Spell spell,SoldierState unit,long at,Status? shield,long broken)> spellMarks=new();

    private void LoadSpellArt()
    {
        spellArt=new SpellArt[rules.Spells.Count];
        foreach (var kind in rules.Spells.Keys) spellArt[(int)kind]=new SpellArt(kind);
        barrierBreak=Resources.Load<Texture2D>("Art/Spells/BarrierBreak");
    }

    private void OnSpellCast(Spell card,Vec2 center,SoldierState[] targets)
    {
        bool sparse=targets.Length>=6 || Crowded(new Vector2(MapX(center.X),MapY(center.Y)));
        spellBursts.Add((spellArt[(int)card.Kind],center,game.NowMs,sparse));
        foreach (var unit in targets)
        {
            var shield=card.Kind==SpellKind.Barrier?unit.Effect(card.Name,Modifier.Shield):null;
            spellMarks.Add((card,unit,game.NowMs,shield,-1));
        }
    }

    private void DrawSpellGround(long time)
    {
        for (int i=spellBursts.Count-1;i>=0;i--)
        {
            var (art,center,at,_)=spellBursts[i];
            int frame=Tick(time-at);
            if (frame>=16) { spellBursts.RemoveAt(i); continue; }
            Atlas(art.Ground,frame,4,4,MapX(center.X)-224,MapY(center.Y)-112,448,224);
        }
        if (spell==null || !OnMap || dragging) return;
        var point=WorldPoint;
        var preview=spellArt[(int)spell.Kind];
        bool valid=false;
        if (game.Phase==Phase.Battle && CanTarget(point) && game.Remaining(Side.Player,spell.Kind)==0)
        {
            foreach (var unit in (spell.Friendly?Player:Enemy).Soldiers.Values)
            {
                if (!GameController.IsSpellTarget(spell,Side.Player,point,unit)) continue;
                valid=true;
                Atlas(preview.Target,0,1,1,Mathf.Round(MapX(unit.Position.X))-28,
                    Mathf.Round(MapY(unit.Position.Y))-8,56,16);
            }
        }
        Atlas(valid?preview.Aim:preview.Invalid,0,1,1,mouse.x-224,mouse.y-112,448,224);
    }

    private void DrawSpellEffects(long time)
    {
        foreach (var (art,center,at,sparse) in spellBursts)
        {
            var point=new Vector2(MapX(center.X),MapY(center.Y));
            Atlas(sparse?art.Sparse:art.Cast,Tick(time-at),4,4,
                point.x-224,point.y-384,448,512);
        }
        for (int i=spellMarks.Count-1;i>=0;i--)
        {
            var (card,unit,at,shield,broken)=spellMarks[i];
            int frame=Tick(time-at);
            if (shield!=null && shield.Power==0 && broken<0 && time<shield.End)
            {
                broken=time;
                spellMarks[i]=(card,unit,at,shield,broken);
            }
            var point=AimPoint(unit)-new Vector2(Scroll,0);
            if (broken>=0)
            {
                int burst=Tick(time-broken);
                if (burst>=8) spellMarks.RemoveAt(i);
                else Atlas(barrierBreak,burst,4,2,point.x-48,point.y-48,96,96);
                continue;
            }
            bool active=card.Kind switch
            {
                SpellKind.Lightning=>frame<12,
                SpellKind.Heal=>frame<24,
                SpellKind.Frost=>unit.Active(card.Name,Modifier.Slow),
                SpellKind.Barrier=>shield!.Power>0,
                SpellKind.Anthem=>unit.Active(card.Name,Modifier.Attack),
                _=>false
            };
            if (!active || card.DurationMs>0 && (time-at>=card.DurationMs || !unit.Alive ||
                !game.GetSide(unit.Side).Soldiers.ContainsKey(unit.Id)))
            {
                spellMarks.RemoveAt(i);
                continue;
            }
            frame%=card.Kind==SpellKind.Anthem?36:24;
            if (frame<24) Atlas(spellArt[(int)card.Kind].Mark,frame,4,6,point.x-48,point.y-48,96,96);
        }
    }
}
}
