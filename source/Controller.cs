using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KeyLens {
    internal sealed class Controller : Form {
        public enum ModeKind { Idle, Scanning, Hints, Grid, Working }
        public ModeKind Mode { get; private set; }
        public int CompletedActions { get; private set; }
        public readonly HintOverlay Overlay=new HintOverlay();
        public Preferences Settings;
        public bool HotkeyReady { get; private set; }
        public string RegistrationMessage { get; private set; }
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer timer;
        readonly Native.HookProc hookCallback;
        readonly HashSet<int> swallowed=new HashSet<int>();
        readonly Stack<Rectangle> gridHistory=new Stack<Rectangle>();
        readonly bool testing;
        IntPtr hook, targetWindow;
        Rectangle targetBounds, gridArea;
        Point crosshair;
        ScanResult currentScan;
        WorkerJob job;
        HomeForm home;
        int generation;
        bool closing, refreshInProgress;
        DateTime refreshAfter;
        string prefix="";
        static readonly uint[] ModifierOptions={ Native.MOD_CONTROL|Native.MOD_ALT,Native.MOD_CONTROL|Native.MOD_SHIFT,Native.MOD_ALT|Native.MOD_SHIFT,Native.MOD_CONTROL|Native.MOD_ALT };
        static readonly Keys[] KeyOptions={Keys.Space,Keys.Space,Keys.Space,Keys.F};
        public static readonly string[] ShortcutNames={"Ctrl + Alt + Space","Ctrl + Shift + Space","Alt + Shift + Space","Ctrl + Alt + F"};
        public string ShortcutName { get { return ShortcutNames[Settings.ShortcutIndex]; } }
        public Controller(bool test) {
            testing=test; Settings=test?new Preferences():Preferences.Load();
            Settings.ShortcutIndex=Math.Max(0,Math.Min(ShortcutNames.Length-1,Settings.ShortcutIndex));
            Settings.HintSizeIndex=Math.Max(0,Math.Min(2,Settings.HintSizeIndex)); Overlay.HintSizeIndex=Settings.HintSizeIndex;
            Text="KeyLens Controller"; ShowInTaskbar=false; FormBorderStyle=FormBorderStyle.FixedToolWindow; Opacity=0;
            var ignored=Handle;
            var menu=new ContextMenuStrip();
            menu.Items.Add("Help and settings",null,delegate { ShowHome(); });
            menu.Items.Add("Open practice window",null,delegate { OpenDemo(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit KeyLens",null,delegate { Quit(); });
            tray=new NotifyIcon { Icon=Theme.MakeIcon(), Text="KeyLens - "+ShortcutName, ContextMenuStrip=menu, Visible=!test };
            tray.DoubleClick+=delegate { ShowHome(); };
            hookCallback=KeyboardHook;
            hook=Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL,hookCallback,Native.GetModuleHandle(null),0);
            RegisterShortcut(Settings.ShortcutIndex);
            bool grid=Native.RegisterHotKey(Handle,2,Native.MOD_CONTROL|Native.MOD_ALT|Native.MOD_NOREPEAT,(uint)Keys.G);
            bool help=Native.RegisterHotKey(Handle,3,Native.MOD_CONTROL|Native.MOD_ALT|Native.MOD_NOREPEAT,(uint)Keys.K);
            if(!grid || !help) RegistrationMessage=(RegistrationMessage??"")+" An extra shortcut is occupied: "+(!grid?"Ctrl + Alt + G ":"")+(!help?"Ctrl + Alt + K":"")+".";
            if(hook==IntPtr.Zero) { HotkeyReady=false; RegistrationMessage="Keyboard input could not be connected. Restart KeyLens."; }
            timer=new System.Windows.Forms.Timer { Interval=250 }; timer.Tick+=Tick; timer.Start();
        }
        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }
        public bool RegisterShortcut(int index) {
            if(index<0 || index>=KeyOptions.Length) return false;
            int old=Settings.ShortcutIndex;
            Native.UnregisterHotKey(Handle,1);
            bool okay=Native.RegisterHotKey(Handle,1,ModifierOptions[index]|Native.MOD_NOREPEAT,(uint)KeyOptions[index]);
            if(okay) {
                Settings.ShortcutIndex=index; HotkeyReady=true; RegistrationMessage=null;
                if(tray!=null) tray.Text="KeyLens - "+ShortcutName;
                return true;
            }
            HotkeyReady=Native.RegisterHotKey(Handle,1,ModifierOptions[old]|Native.MOD_NOREPEAT,(uint)KeyOptions[old]);
            RegistrationMessage="That shortcut is already used by another app. Choose a different shortcut."; return false;
        }
        protected override void WndProc(ref Message message) {
            if(message.Msg==Native.WM_HOTKEY) {
                int id=message.WParam.ToInt32();
                if(id==1) { if(Mode!=ModeKind.Idle) Cancel(); else BeginHints(false); }
                if(id==2) { Cancel(); BeginHints(true); }
                if(id==3) { Cancel(); ShowHome(); }
            }
            base.WndProc(ref message);
        }
        IntPtr KeyboardHook(int code,IntPtr wp,IntPtr lp) {
            if(code<0) return Native.CallNextHookEx(hook,code,wp,lp);
            int message=wp.ToInt32(); var data=(Native.Kbd)Marshal.PtrToStructure(lp,typeof(Native.Kbd)); int key=(int)data.vkCode;
            bool down=message==Native.WM_KEYDOWN || message==Native.WM_SYSKEYDOWN;
            bool up=message==Native.WM_KEYUP || message==Native.WM_SYSKEYUP;
            if(up && swallowed.Remove(key)) return new IntPtr(1);
            if(!down || Mode==ModeKind.Idle) return Native.CallNextHookEx(hook,code,wp,lp);
            if(key==0x10 || key==0x11 || key==0x12 || (key>=0xA0 && key<=0xA5)) return Native.CallNextHookEx(hook,code,wp,lp);
            bool control=(Native.GetAsyncKeyState(0x11)&0x8000)!=0, alt=(Native.GetAsyncKeyState(0x12)&0x8000)!=0;
            if(key==0x5B || key==0x5C || control || alt) {
                bool hotkey=(key==(int)KeyOptions[Settings.ShortcutIndex]) || (control && alt && (key==(int)Keys.G || key==(int)Keys.K));
                if(!hotkey) BeginInvoke(new Action(Cancel));
                return Native.CallNextHookEx(hook,code,wp,lp);
            }
            if(swallowed.Add(key)) {
                bool shift=(Native.GetAsyncKeyState(0x10)&0x8000)!=0;
                BeginInvoke(new Action(delegate { HandleKey((Keys)key,shift); }));
            }
            return new IntPtr(1);
        }
        void HandleKey(Keys key,bool shift) {
            if(Mode==ModeKind.Idle) return;
            if(key==Keys.Escape) {
                bool working=Mode==ModeKind.Working; Cancel();
                if(working) Notify("Stopped waiting. The app may already have handled the action.");
                return;
            }
            if(Mode==ModeKind.Working) return;
            if(!Native.IsForeground(targetWindow)) { Cancel(); return; }
            if(key==Keys.Space) { BeginGrid(); return; }
            if(key==Keys.F5) { StartScan(false); return; }
            if(Mode==ModeKind.Scanning) return;
            if(key==Keys.Back) {
                if(prefix.Length>0) prefix=prefix.Substring(0,prefix.Length-1);
                else if(Mode==ModeKind.Grid && gridHistory.Count>0) { gridArea=gridHistory.Pop(); MakeGrid(); }
                UpdateOverlay(); return;
            }
            if(Mode==ModeKind.Grid) {
                if(key==Keys.Enter) { ClickGrid(); return; }
                int step=shift?10:1;
                if(key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down) {
                    crosshair.X=Math.Max(targetBounds.Left,Math.Min(targetBounds.Right-1,crosshair.X+(key==Keys.Left?-step:key==Keys.Right?step:0)));
                    crosshair.Y=Math.Max(targetBounds.Top,Math.Min(targetBounds.Bottom-1,crosshair.Y+(key==Keys.Up?-step:key==Keys.Down?step:0)));
                    UpdateOverlay(); return;
                }
            }
            if(key<Keys.A || key>Keys.Z) return;
            string next=prefix+((char)(int)key).ToString();
            var matches=Overlay.Targets.Where(t=>t.Label.StartsWith(next,StringComparison.Ordinal)).ToList();
            if(matches.Count==0) { prefix=""; UpdateOverlay(); return; }
            prefix=next; refreshAfter=DateTime.UtcNow.AddSeconds(2);
            var exact=matches.FirstOrDefault(t=>t.Label==prefix);
            if(exact==null) { UpdateOverlay(); return; }
            if(Mode==ModeKind.Grid) {
                if(gridArea.Width>6 && gridArea.Height>6) { gridHistory.Push(gridArea); gridArea=exact.Bounds; }
                MakeGrid(); UpdateOverlay();
            } else Activate(exact);
        }
        public void BeginHints(bool grid) {
            if(hook==IntPtr.Zero) { Notify("Restart KeyLens to connect keyboard input."); return; }
            targetWindow=Native.Root(Native.GetForegroundWindow());
            targetBounds=Rectangle.Intersect(Native.Bounds(targetWindow),SystemInformation.VirtualScreen);
            if(targetWindow==IntPtr.Zero || targetBounds.Width<40 || targetBounds.Height<40 || Native.IsIconic(targetWindow)) return;
            prefix=""; currentScan=null;
            if(grid) BeginGrid(); else StartScan(false);
        }
        void StartScan(bool refresh) {
            if(targetWindow==IntPtr.Zero || !Native.IsForeground(targetWindow)) { Cancel(); return; }
            if(!refresh) {
                StopJob(); generation++; prefix=""; Mode=ModeKind.Scanning;
                Overlay.Targets=new List<Target>(); Overlay.Grid=false; Overlay.Prefix="";
                Overlay.Status="Finding controls"; Overlay.Detail="Esc cancel    /    Space switch to grid";
                Overlay.Present(targetBounds);
            }
            int version=generation; string prefixAtStart=prefix;
            var taskJob=new WorkerJob(); job=taskJob; refreshInProgress=refresh;
            IntPtr window=targetWindow;
            Task.Run(delegate { return taskJob.Run<ScanResult>("--scan",null,window,5500); }).ContinueWith(task=>{
                if(closing || IsDisposed) return;
                try { BeginInvoke(new Action(delegate {
                    if(version!=generation || closing) return;
                    refreshInProgress=false; job=null;
                    if(!Native.IsForeground(targetWindow)) { Cancel(); return; }
                    ScanResult result=task.IsFaulted?null:task.Result;
                    if(refresh && (prefix!=prefixAtStart || prefix.Length>0)) { refreshAfter=DateTime.UtcNow.AddSeconds(2); return; }
                    if(result==null || !string.IsNullOrEmpty(result.Error) || result.Targets.Count==0) {
                        if(refresh) { refreshAfter=DateTime.UtcNow.AddSeconds(4); return; }
                        string reason=result==null?"This app took too long to respond.":!string.IsNullOrEmpty(result.Error)?result.Error:"No accessible controls found.";
                        BeginGrid(); Overlay.Detail=reason+"  Type a label to zoom; Enter clicks."; Overlay.Invalidate(); return;
                    }
                    if(currentScan!=null && currentScan.Window==result.Window) PreserveLabels(currentScan.Targets,result.Targets);
                    currentScan=result; Mode=ModeKind.Hints; Overlay.Targets=result.Targets;
                    refreshAfter=DateTime.UtcNow.AddSeconds(2); UpdateOverlay();
                })); } catch(InvalidOperationException) { }
            });
        }
        static void PreserveLabels(List<Target> oldTargets,List<Target> newTargets) {
            int length=newTargets[0].Label.Length;
            if(oldTargets.Any(t=>t.Label.Length!=length)) return;
            var old=oldTargets.ToDictionary(t=>t.Id,t=>t.Label);
            var used=new HashSet<string>();
            foreach(var t in newTargets) {
                string label; t.Label=old.TryGetValue(t.Id,out label)?label:null;
                if(t.Label!=null) used.Add(t.Label);
            }
            int capacity=1; for(int i=0;i<length;i++) capacity*=Hints.Alphabet.Length;
            var pool=new Queue<string>(Hints.Codes(capacity).Where(c=>!used.Contains(c)));
            foreach(var t in newTargets) if(t.Label==null) t.Label=pool.Dequeue();
        }
        void BeginGrid() {
            StopJob(); generation++; Mode=ModeKind.Grid; gridHistory.Clear(); gridArea=targetBounds; MakeGrid(); UpdateOverlay();
        }
        void MakeGrid() {
            prefix=""; crosshair=new Point(gridArea.Left+gridArea.Width/2,gridArea.Top+gridArea.Height/2);
            Overlay.Targets=Hints.Grid(gridArea,6,4);
        }
        void UpdateOverlay() {
            Overlay.HintSizeIndex=Settings.HintSizeIndex;
            Overlay.Prefix=prefix; Overlay.Grid=Mode==ModeKind.Grid;
            Overlay.GridArea=gridArea; Overlay.Crosshair=crosshair;
            if(Mode==ModeKind.Grid) {
                Overlay.Status="Grid  /  zoom "+gridHistory.Count;
                Overlay.Detail="Type to zoom  /  Enter click  /  Arrows adjust  /  Backspace back  /  Esc cancel";
            } else {
                Overlay.Status=Overlay.Targets.Count+" controls";
                Overlay.Detail="Type a label  /  Space grid  /  F5 refresh  /  Esc exit";
                if(currentScan!=null && currentScan.Truncated) Overlay.Detail="First 1,500 controls  /  Scroll and reopen for more  /  Space grid";
            }
            Overlay.Present(targetBounds);
        }
        void Activate(Target target) {
            StopJob(); generation++; int version=generation;
            Mode=ModeKind.Working;
            Overlay.Targets=new List<Target>(); Overlay.Prefix=""; Overlay.Grid=false;
            Overlay.Status="Activating control"; Overlay.Detail="Continue typing when this panel disappears."; Overlay.Present(targetBounds);
            var request=new ActionRequest { Window=targetWindow.ToInt64(), ProcessId=currentScan.ProcessId, Target=target };
            var taskJob=new WorkerJob(); job=taskJob;
            Task.Run(delegate { return taskJob.Run<ActionResult>("--activate",request,IntPtr.Zero,4500); }).ContinueWith(task=>{
                if(closing || IsDisposed) return;
                try { BeginInvoke(new Action(delegate {
                    if(version!=generation || closing) return;
                    job=null; prefix="";
                    var result=task.IsFaulted?null:task.Result;
                    CompletedActions++;
                    if(result!=null && result.Success && Settings.KeepHintsOpen && !result.TypingReady && target.Action!="Focus") {
                        IntPtr nextWindow=Native.Root(Native.GetForegroundWindow());
                        Rectangle nextBounds=Rectangle.Intersect(Native.Bounds(nextWindow),SystemInformation.VirtualScreen);
                        if(nextWindow!=IntPtr.Zero && !Native.IsIconic(nextWindow) && nextBounds.Width>=40 && nextBounds.Height>=40) {
                            if(nextWindow!=targetWindow) currentScan=null;
                            targetWindow=nextWindow; targetBounds=nextBounds; StartScan(false); return;
                        }
                    }
                    Mode=ModeKind.Idle; Overlay.Hide();
                    if(result==null) Notify("The app did not confirm the action. Check it before trying again.");
                    else if(!result.Success) Notify(result.Message);
                })); } catch(InvalidOperationException) { }
            });
        }
        void ClickGrid() {
            IntPtr window=targetWindow; Point point=crosshair; Rectangle before=targetBounds;
            Cancel();
            var delay=new System.Windows.Forms.Timer { Interval=90 };
            delay.Tick+=delegate { delay.Stop(); delay.Dispose();
                Rectangle now=Rectangle.Intersect(Native.Bounds(window),SystemInformation.VirtualScreen);
                if(before!=now || !Native.Click(window,point.X,point.Y)) Notify("The window moved or Windows blocked the click. Open grid mode again.");
            }; delay.Start();
        }
        void Tick(object sender,EventArgs e) {
            if(Mode==ModeKind.Idle) return;
            if(Mode==ModeKind.Working) {
                if(!Native.IsForeground(targetWindow) || Rectangle.Intersect(Native.Bounds(targetWindow),SystemInformation.VirtualScreen)!=targetBounds) Overlay.Hide();
                return;
            }
            Rectangle now=Rectangle.Intersect(Native.Bounds(targetWindow),SystemInformation.VirtualScreen);
            if(!Native.IsForeground(targetWindow)) { Cancel(); return; }
            if(now!=targetBounds) {
                if(now.Width<40 || now.Height<40) { Cancel(); return; }
                targetBounds=now;
                if(Mode==ModeKind.Grid) BeginGrid(); else StartScan(false);
                return;
            }
            if(Mode==ModeKind.Hints && prefix.Length==0 && !refreshInProgress && DateTime.UtcNow>=refreshAfter) StartScan(true);
        }
        void StopJob() { if(job!=null) { job.Cancel(); job=null; } refreshInProgress=false; }
        public void Cancel() { generation++; StopJob(); Mode=ModeKind.Idle; prefix=""; Overlay.Hide(); }
        public void Notify(string text) { if(!testing) { tray.BalloonTipTitle="KeyLens"; tray.BalloonTipText=text; tray.ShowBalloonTip(3500); } }
        public void ShowHome() {
            Cancel();
            if(home==null || home.IsDisposed) home=new HomeForm(this);
            home.Show(); home.WindowState=FormWindowState.Normal; home.Activate();
        }
        public void OpenDemo() { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath,"--demo") { UseShellExecute=false }); }
        public void Quit() { Close(); Application.ExitThread(); }
        protected override void Dispose(bool disposing) {
            if(disposing && !closing) {
                closing=true; Cancel(); timer.Stop(); timer.Dispose();
                Native.UnregisterHotKey(Handle,1); Native.UnregisterHotKey(Handle,2); Native.UnregisterHotKey(Handle,3);
                if(hook!=IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook=IntPtr.Zero; }
                tray.Visible=false; var icon=tray.Icon; tray.Dispose(); icon.Dispose(); Overlay.Dispose();
                if(home!=null) home.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
