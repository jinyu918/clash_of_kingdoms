#nullable enable
using UnityEngine;

namespace ClashOfKingdoms.Demo
{
internal static class ForgeMap
{
    public const int Width=1280, Height=720, Span=3*Width;
    public const int Left=208, Top=144, Col=96, Row=72, Gap=40, Bottom=Top+6*Row;
    public const int Gate=Left+3*Col+Gap/2;
    public const float ScrollUnit=Width/8f;
    public const int MiniLeft=460, MiniTop=16, MiniWidth=120, MiniHeight=48;
    public const float MiniUnit=MiniWidth/8f;
    private static readonly float[] world={0,2.5f,3.5f,7.5f,8,16,16.5f,20.5f,21.5f,24};
    private static readonly float[] pixels={Left,ColumnX(3),ColumnX(4),ColumnX(8),Width,2*Width,
        Span-ColumnX(8),Span-ColumnX(4),Span-ColumnX(3),Span-Left};
    private static float ColumnX(int col) => Left+(col-.5f)*Col+(col>3?Gap:0);

    private static float Project(float n,float[] from,float[] to)
    {
        int i=1;
        while (i<from.Length-1 && n>from[i]) i++;
        return Mathf.LerpUnclamped(to[i-1],to[i],(n-from[i-1])/(from[i]-from[i-1]));
    }
    public static float X(double worldX) => Project((float)worldX,world,pixels);
    public static float Y(double worldY) => Bottom-(float)worldY*Row;
    public static Vec2 World(Vector2 point) => new(Project(point.x,pixels,world),(Bottom-point.y)/Row);
    public static Vector2 Center(Side side,Cell cell)
    {
        float x=ColumnX(cell.Col);
        return new Vector2(side==Side.Player?x:Span-x,Top+(cell.Row-.5f)*Row);
    }
    public static Cell? CellAt(Side side,Vector2 point)
    {
        float x=(side==Side.Player?point.x:Span-point.x)-Left;
        if (point.y<Top || point.y>=Bottom || x<0 || x>=8*Col+Gap) return null;
        if (x>=3*Col)
        {
            if (x<3*Col+Gap) return null;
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
        float left=(float)(center.X-radius),right=(float)(center.X+radius);
        float top=Y(center.Y+radius),height=2*Row*(float)radius;
        GUI.color=color;
        for (int i=1;i<world.Length;i++)
        {
            float a=Mathf.Max(left,world[i-1]),b=Mathf.Min(right,world[i]);
            if (a>=b) continue;
            GUI.DrawTextureWithTexCoords(new Rect(X(a)-scroll,top,X(b)-X(a),height),ring,
                new Rect((a-left)/(right-left),0,(b-a)/(right-left),1));
        }
        GUI.color=Color.white;
    }
}
}
