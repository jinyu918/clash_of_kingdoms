#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClashOfKingdoms.Demo
{
internal sealed class ForgeUnits
{
    [Serializable]
    internal struct Clip
    {
        public int top, width, height, x, y, frames;

        public Rect UV(Texture2D sheet,int facing,int frame)
        {
            int columns=sheet.width/width;
            int index=facing*frames+frame;
            return Region(sheet,index%columns*width,top+index/columns*height,width,height);
        }
    }

    [Serializable]
    internal struct Projectile
    {
        public int top, width, height, frames;
        public Vector2 pivot;
        public Vector2[] offsets;
    }

    [Serializable]
    internal sealed class Form
    {
        public string id="";
        public int index, bar, height, aim, impact, portraitSize;
        public Clip idle, move, ready, attack, transform, death;
        public Projectile shot;
        [NonSerialized] public Texture2D? sheet;

        public Texture2D Sheet => sheet ??= Load(id);
    }

    [Serializable]
    private sealed class Catalog
    {
        public Form[] units=null!;
        public Projectile link;
    }

    private readonly Dictionary<string,Form> forms=new();
    private readonly Texture2D portraits=Load("Portraits"), statues=Load("Statues"), shadows=Load("Shadows");
    private readonly Texture2D frame=Load("Frame"), ally=Load("AllyFill"), enemy=Load("EnemyFill");
    private readonly Texture2D projectiles=Load("Projectiles");
    internal readonly Projectile Link;

    private static Texture2D Load(string name) => Resources.Load<Texture2D>("Art/Units/"+name);
    internal ForgeUnits()
    {
        var catalog=JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("Art/Units/Clips").text);
        foreach (var form in catalog.units) forms.Add(form.id,form);
        Link=catalog.link;
    }

    internal Form this[string id] => forms[id];
    internal Form For(SoldierState soldier) => forms[soldier.King!=null?"H1":soldier.BearForm?"E6_Bear":soldier.Definition.Id];

    internal Form DisplayForm(SoldierState soldier,long time) =>
        soldier.BearForm && (time-soldier.TransformedAt)*30<forms["E6"].transform.frames*1000
            ? forms["E6"] : For(soldier);

    internal void ReleaseSheets()
    {
        foreach (var form in forms.Values)
        {
            if (form.sheet==null) continue;
            Resources.UnloadAsset(form.sheet);
            form.sheet=null;
        }
    }

    private static Rect Region(Texture2D sheet,int x,int y,int width,int height) =>
        new(x/(float)sheet.width,1-(y+height)/(float)sheet.height,width/(float)sheet.width,height/(float)sheet.height);

    internal void DrawPortrait(string id,Rect rect)
    {
        var form=forms[id];
        int side=form.portraitSize, pad=(100-side)/2;
        GUI.DrawTextureWithTexCoords(rect,portraits,
            Region(portraits,form.index%7*100+pad,form.index/7*100+pad,side,side));
    }

    internal Rect DrawStatue(string id,Side side,Vector2 center)
    {
        int index=forms[id].index+(side==Side.Computer?21:0);
        var bounds=new Rect(center.x-48,center.y-80,96,108);
        GUI.DrawTextureWithTexCoords(bounds,statues,
            Region(statues,index%7*96,index/7*108,96,108));
        return bounds;
    }

    internal void DrawShadow(int index,Vector2 foot) =>
        GUI.DrawTextureWithTexCoords(new Rect(foot.x-40,foot.y-14,80,28),shadows,
            Region(shadows,index%7*80,index/7*28,80,28));

    internal void DrawHealth(SoldierState s,Rect bar)
    {
        GUI.DrawTexture(bar,frame);
        GUI.DrawTexture(new Rect(bar.x+1,bar.y+1,Mathf.Ceil((bar.width-2)*(float)s.Health),bar.height-2),
            s.Side==Side.Player?ally:enemy);
    }

    internal void DrawProjectile(Projectile shot,int tick,Vector2 point,Vector2 direction,bool beam)
    {
        float scale=beam?direction.magnitude/(shot.width-16):1;
        var before=GUI.matrix;
        float angle=Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg;
        GUI.matrix=before*Matrix4x4.TRS(point,Quaternion.Euler(0,0,angle),Vector3.one);
        GUI.DrawTextureWithTexCoords(new Rect(-shot.pivot.x*scale,-shot.pivot.y,shot.width*scale,shot.height),
            projectiles,Region(projectiles,tick%shot.frames*shot.width,shot.top,shot.width,shot.height));
        GUI.matrix=before;
    }
}
}
