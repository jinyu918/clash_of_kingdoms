#nullable enable
using UnityEngine;
using static ClashOfKingdoms.BattlefieldLayout;

namespace ClashOfKingdoms.Demo
{
internal static class ForgeMap
{
    public const int Height=720, Top=144, Bottom=Top+RuleConfig.GridRows*Row;
    public const float ScrollUnit=Width/8f;
    public const int MiniLeft=460, MiniTop=16, MiniWidth=120, MiniHeight=48;
    public const float MiniUnit=MiniWidth/8f;

    public static float X(double worldX) => (float)PixelX(worldX);
    public static float Y(double worldY) => Bottom-(float)worldY*Row;
    public static Vec2 World(Vector2 point) => new(WorldX(point.x),(Bottom-point.y)/Row);
    public static Vector2 Center(Side side,Cell cell)
    {
        var point=Spawn(side,cell);
        return new Vector2(X(point.X),Y(point.Y));
    }
    public static Cell? CellAt(Side side,Vector2 point)
    {
        float x=(side==Side.Player?point.x:Span-point.x)-Left;
        if (point.y<Top || point.y>=Bottom || x<0 || x>=RuleConfig.GridColumns*Col+Gap) return null;
        if (x>=RearColumns*Col)
        {
            if (x<RearColumns*Col+Gap) return null;
            x-=Gap;
        }
        return new Cell(1+(int)((point.y-Top)/Row),1+(int)(x/Col));
    }
    public static float Opacity(float dx,float dy) =>
        Mathf.SmoothStep(.32f,1,Mathf.InverseLerp(52,130,Mathf.Sqrt(dx*dx+.64f*dy*dy)));

    public static float MiniX(float x) => MiniLeft+2*Mathf.Floor(x*MiniWidth/(2*Width)+.5f);
    public static Vector2 Marker(Vec2 unit) => new(
        Mathf.Clamp(MiniX(X(unit.X)),MiniLeft+4,MiniLeft+3*MiniWidth-4),
        MiniTop+Mathf.Clamp(2*Mathf.Floor(Y(unit.Y)*MiniHeight/(2*Height)+.5f),4,MiniHeight-4));

    public static void DrawRange(Texture2D ring,Vec2 center,double radius,float scroll,Color color)
    {
        float left=X(center.X-radius),right=X(center.X+radius);
        float start=Mathf.Max(Left,left),end=Mathf.Min(Span-Left,right);
        if (start>=end) return;
        GUI.color=color;
        GUI.DrawTextureWithTexCoords(new Rect(start-scroll,Y(center.Y+radius),end-start,2*Row*(float)radius),ring,
            new Rect((start-left)/(right-left),0,(end-start)/(right-left),1));
        GUI.color=Color.white;
    }
}
}
