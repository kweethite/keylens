using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace KeyLens {
    internal static class Theme {
        public static readonly Color Background=Color.FromArgb(17,23,35), Panel=Color.FromArgb(27,36,51),
            Accent=Color.FromArgb(116,239,201), Text=Color.FromArgb(236,242,249), Muted=Color.FromArgb(159,175,195), Border=Color.FromArgb(54,70,89);
        public static GraphicsPath Rounded(Rectangle r, int radius) {
            int d=radius*2; var path=new GraphicsPath();
            path.AddArc(r.X,r.Y,d,d,180,90); path.AddArc(r.Right-d,r.Y,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); path.AddArc(r.X,r.Bottom-d,d,d,90,90); path.CloseFigure(); return path;
        }
        public static void RoundFill(Graphics g, Rectangle r, Color color, int radius) {
            using(var b=new SolidBrush(color)) using(var p=Rounded(r,radius)) g.FillPath(b,p);
        }
        public static Label Label(string text, int x,int y,int width,int height,float size,Color color, bool bold=false) {
            return new Label { Text=text, Location=new Point(x,y), Size=new Size(width,height), ForeColor=color, BackColor=Color.Transparent,
                Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular), UseMnemonic=false };
        }
        public static Button Button(string text,int x,int y,int width,bool primary) {
            var button=new Button { Text=text, Location=new Point(x,y), Size=new Size(width,42), FlatStyle=FlatStyle.Flat,
                BackColor=primary?Accent:Panel, ForeColor=primary?Background:Text, Cursor=Cursors.Hand, Font=new Font("Segoe UI",10,FontStyle.Bold) };
            button.FlatAppearance.BorderColor=primary?Accent:Border; return button;
        }
        public static Icon MakeIcon() {
            using(var bitmap=new Bitmap(32,32)) using(var g=Graphics.FromImage(bitmap)) {
                g.Clear(Background); using(var pen=new Pen(Accent,3)) { g.DrawEllipse(pen,5,5,16,16); g.DrawLine(pen,19,20,27,28); }
                IntPtr handle=bitmap.GetHicon(); try { return (Icon)Icon.FromHandle(handle).Clone(); } finally { DestroyIcon(handle); }
            }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
    }
    internal static class HintLayout {
        public static bool IsCaption(Target target,Rectangle viewport,float scale) {
            string id=target.AutomationId??"";
            bool named=id=="Minimize" || id=="Maximize" || id=="Restore" || id=="Close";
            return named && target.Y<viewport.Top+50*scale && target.X>viewport.Left+viewport.Width/2;
        }
        public static Rectangle Place(Target target,Rectangle viewport,Size size,List<Rectangle> occupied,float scale) {
            Rectangle box=target.Bounds; box.Offset(-viewport.Left,-viewport.Top);
            int gap=Math.Max(2,(int)(2*scale)), w=size.Width,h=size.Height;
            bool caption=IsCaption(target,viewport,scale);
            var candidates=new List<Rectangle>();
            if(caption) {
                // Caption glyphs must remain visible: labels sit just below their buttons.
                candidates.Add(new Rectangle(box.X+(box.Width-w)/2,box.Bottom+gap,w,h));
                candidates.Add(new Rectangle(box.X,box.Bottom+gap+h+gap,w,h));
                candidates.Add(new Rectangle(box.Right-w,box.Bottom+gap+h+gap,w,h));
            } else {
                candidates.Add(new Rectangle(box.X,box.Y-h-gap,w,h));
                candidates.Add(new Rectangle(box.Right-w,box.Y-h-gap,w,h));
                candidates.Add(new Rectangle(box.X-w-gap,box.Y+(box.Height-h)/2,w,h));
                candidates.Add(new Rectangle(box.Right+gap,box.Y+(box.Height-h)/2,w,h));
                candidates.Add(new Rectangle(box.X,box.Bottom+gap,w,h));
                candidates.Add(new Rectangle(box.Right-w,box.Bottom+gap,w,h));
                candidates.Add(new Rectangle(box.X+1,box.Y+1,w,h));
            }
            Rectangle best=Rectangle.Empty; long bestScore=long.MaxValue;
            for(int i=0;i<candidates.Count;i++) {
                var badge=candidates[i];
                if(badge.Left<0 || badge.Top<0 || badge.Right>viewport.Width || badge.Bottom>viewport.Height) continue;
                Rectangle ownOverlap=Rectangle.Intersect(badge,box);
                long score=(long)ownOverlap.Width*ownOverlap.Height*1000+i;
                foreach(var previous in occupied) { var overlap=Rectangle.Intersect(badge,previous); score+=(long)overlap.Width*overlap.Height*10000; }
                if(score<bestScore) { bestScore=score; best=badge; }
            }
            if(best!=Rectangle.Empty) return best;
            return new Rectangle(Math.Max(0,Math.Min(viewport.Width-w,box.X)),Math.Max(0,Math.Min(viewport.Height-h,box.Bottom+gap)),w,h);
        }
    }
    internal sealed class HintOverlay : Form {
        public List<Target> Targets=new List<Target>();
        public string Prefix="", Status="", Detail="";
        public bool Grid;
        public Rectangle GridArea;
        public Point Crosshair;
        public int HintSizeIndex;
        public HintOverlay() {
            FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false; TopMost=true; BackColor=Color.Fuchsia; TransparencyKey=Color.Fuchsia;
            Opacity=0.97; DoubleBuffered=true; StartPosition=FormStartPosition.Manual; AutoScaleMode=AutoScaleMode.None;
            Text="KeyLens hints";
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var p=base.CreateParams; p.ExStyle|=0x08000000|0x00000080|0x00000020; return p; } }
        protected override void WndProc(ref Message message) {
            if(message.Msg==0x0021) { message.Result=new IntPtr(3); return; }
            if(message.Msg==0x0084) { message.Result=new IntPtr(-1); return; }
            base.WndProc(ref message);
        }
        public void Present(Rectangle bounds) { Bounds=bounds; if(!Visible) Show(); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) {
            base.OnPaint(e); var g=e.Graphics; float scale=g.DpiX/96f;
            g.SmoothingMode=SmoothingMode.None;
            int sizeIndex=Math.Max(0,Math.Min(2,HintSizeIndex));
            using(var labelFont=new Font("Consolas",(11+sizeIndex*2)*scale,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var statusFont=new Font("Segoe UI",11*scale,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var detailFont=new Font("Segoe UI",11*scale,FontStyle.Regular,GraphicsUnit.Pixel)) {
                var occupied=new List<Rectangle>();
                // Put guidance in the least crowded region, and draw hints above it.
                bool compact=!Grid && Targets.Count>0;
                int cardW=Math.Min(Width-16,(int)((compact?470:570)*scale)), cardH=(int)((compact?28:48)*scale);
                if(cardW>40 && Height>cardH+12) {
                    var candidates=new[]{
                        new Rectangle((Width-cardW)/2,Height-cardH-8,cardW,cardH),
                        new Rectangle((Width-cardW)/2,8,cardW,cardH),
                        new Rectangle((Width-cardW)/2,(Height-cardH)/2,cardW,cardH)
                    };
                    Rectangle card=candidates.OrderBy(r=>Targets.Count(t=>r.IntersectsWith(Local(t.Bounds)))).First();
                    Theme.RoundFill(g,card,Theme.Background,8);
                    string title="KEYLENS  /  "+Status+(Prefix.Length>0?"   "+Prefix:"")+(compact?"    /    Esc exit   Space grid   F5 refresh":"");
                    TextRenderer.DrawText(g,title,statusFont,new Rectangle(card.X+10,card.Y+(int)(6*scale),card.Width-20,(int)(18*scale)),Theme.Text,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
                    if(!compact) TextRenderer.DrawText(g,Detail,detailFont,new Rectangle(card.X+10,card.Y+(int)(27*scale),card.Width-20,(int)(18*scale)),Theme.Muted,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
                }
                if(Grid) {
                    Rectangle area=Local(GridArea);
                    using(var pen=new Pen(Theme.Accent,2)) g.DrawRectangle(pen,area.X,area.Y,Math.Max(1,area.Width-1),Math.Max(1,area.Height-1));
                }
                foreach(var target in Targets) {
                    if(!target.Label.StartsWith(Prefix,StringComparison.Ordinal)) continue;
                    Rectangle box=Local(target.Bounds);
                    Size size=TextRenderer.MeasureText(target.Label,labelFont,Size.Empty,TextFormatFlags.NoPadding);
                    int w=size.Width+(int)(6*scale),h=(int)((16+sizeIndex*4)*scale);
                    int x=Grid?box.X+box.Width/2-w/2:box.X, y=Grid?box.Y+box.Height/2-h/2:box.Y-4;
                    var badge=new Rectangle(Clamp(x,0,Math.Max(0,Width-w)),Clamp(y,0,Math.Max(0,Height-h)),w,h);
                    if(Grid) {
                        using(var pen=new Pen(Theme.Border)) g.DrawRectangle(pen,box.X,box.Y,Math.Max(1,box.Width-1),Math.Max(1,box.Height-1));
                    } else {
                        badge=HintLayout.Place(target,Bounds,new Size(w,h),occupied,scale);
                        int bx=badge.X+badge.Width/2,by=badge.Y+badge.Height/2;
                        int anchorX=Clamp(bx,box.Left,box.Right),anchorY=Clamp(by,box.Top,box.Bottom);
                        int edgeX=Clamp(anchorX,badge.Left,badge.Right),edgeY=Clamp(anchorY,badge.Top,badge.Bottom);
                        using(var pen=new Pen(Theme.Muted)) g.DrawLine(pen,anchorX,anchorY,edgeX,edgeY);
                    }
                    occupied.Add(badge);
                    Theme.RoundFill(g,badge,Theme.Background,3);
                    var inner=badge; inner.Inflate(-1,-1); Theme.RoundFill(g,inner,Theme.Accent,2);
                    TextRenderer.DrawText(g,target.Label,labelFont,badge,Theme.Background,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
                }
                if(Grid) {
                    int x=Crosshair.X-Left,y=Crosshair.Y-Top;
                    using(var shadow=new Pen(Theme.Background,5)) { g.DrawLine(shadow,x-10,y,x+10,y); g.DrawLine(shadow,x,y-10,x,y+10); }
                    using(var pen=new Pen(Color.White,2)) { g.DrawLine(pen,x-10,y,x+10,y); g.DrawLine(pen,x,y-10,x,y+10); }
                }
            }
        }
        Rectangle Local(Rectangle bounds) { bounds.Offset(-Left,-Top); return bounds; }
        static int Clamp(int n,int min,int max) { return Math.Max(min,Math.Min(max,n)); }
    }
}
