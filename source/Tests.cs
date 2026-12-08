using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KeyLens {
    internal static class Tests {
        static string log;
        static IntPtr expectedInputWindow;
        static void Assert(bool condition,string name) {
            if(!condition) throw new Exception(name);
            File.AppendAllText(log,"PASS  "+name+Environment.NewLine);
        }
        public static int SelfTest(string path) {
            log=path; File.WriteAllText(log,"KeyLens self-test"+Environment.NewLine);
            try {
                foreach(int count in new[]{0,1,26,27,676,677,1500}) {
                    var codes=Hints.Codes(count);
                    Assert(codes.Count==count && codes.Distinct().Count()==count,"unique hint codes for "+count+" targets");
                    Assert(codes.Select(c=>c.Length).Distinct().Count()<=1,"prefix-free hint codes for "+count+" targets");
                }
                var area=new Rectangle(-1913,-117,1723,941); var grid=Hints.Grid(area,6,4);
                Assert(grid.Count==24,"24 grid regions");
                Assert(grid.Sum(t=>t.Width*t.Height)==area.Width*area.Height,"grid covers every pixel on negative monitor coordinates");
                Assert(grid.All(t=>area.Contains(t.Bounds)),"grid stays inside target bounds");
                bool overlaps=false;
                for(int i=0;i<grid.Count;i++) for(int j=i+1;j<grid.Count;j++) if(grid[i].Bounds.IntersectsWith(grid[j].Bounds)) overlaps=true;
                Assert(!overlaps,"grid regions do not overlap");
                foreach(float scale in new[]{1f,1.25f,1.5f,2f}) {
                    var viewport=new Rectangle(-1200,-400,(int)(1000*scale),(int)(600*scale));
                    var occupied=new List<Rectangle>();
                    for(int i=0;i<3;i++) {
                        var caption=new Target {AutomationId=new[]{"Minimize","Maximize","Close"}[i],X=viewport.Right-(int)((3-i)*46*scale),Y=viewport.Top+(int)(8*scale),Width=(int)(46*scale),Height=(int)(24*scale)};
                        Rectangle badge=HintLayout.Place(caption,viewport,new Size((int)(14*scale),(int)(16*scale)),occupied,scale);
                        Rectangle button=caption.Bounds; button.Offset(-viewport.Left,-viewport.Top);
                        Assert(!badge.IntersectsWith(button) && !occupied.Any(r=>r.IntersectsWith(badge)),"caption label avoids button and adjacent hints at "+scale+"x: "+caption.AutomationId);
                        occupied.Add(badge);
                    }
                }
                Assert(Marshal.SizeOf(typeof(Native.Input))==40,"correct x64 SendInput structure layout");
                string xml=Path.ChangeExtension(path,"roundtrip.xml");
                var expected=new ActionRequest { Window=12345,ProcessId=89,Target=new Target { Id="1,2,3",Name="Save & <close> \u1019",Action="Invoke",X=-50,Y=15,Width=80,Height=22 } };
                XmlFiles.Write(xml,expected); var actual=XmlFiles.Read<ActionRequest>(xml); File.Delete(xml);
                Assert(actual.Target.Name==expected.Target.Name && actual.Target.Bounds==expected.Target.Bounds && actual.Window==expected.Window,"cross-process request roundtrip including Unicode");
                File.AppendAllText(log,"ALL SELF-TESTS PASSED"+Environment.NewLine); return 0;
            } catch(Exception ex) { File.AppendAllText(log,"FAIL  "+ex+Environment.NewLine); return 1; }
        }
        static T UI<T>(Controller c,Func<T> action) { return (T)c.Invoke(action); }
        static void UI(Controller c,Action action) { c.Invoke(action); }
        static void Wait(Func<bool> condition,int milliseconds,string error) {
            var watch=Stopwatch.StartNew();
            while(watch.ElapsedMilliseconds<milliseconds) { if(condition()) return; Thread.Sleep(60); }
            throw new Exception(error);
        }
        static string ReadMarker(string folder,string name) { try { return File.ReadAllText(Path.Combine(folder,name+".txt")); } catch { return ""; } }
        static void Send(params ushort[] keys) {
            if(!Native.IsForeground(expectedInputWindow)) throw new Exception("Test input cancelled because the practice window lost focus.");
            Native.SendKeysForTest(keys);
        }
        static void TypeCode(string code) { foreach(char key in code) { Send((ushort)key); Thread.Sleep(70); } }
        static bool FocusTestWindow(IntPtr window) {
            uint ignored; uint foregroundThread=Native.GetWindowThreadProcessId(Native.GetForegroundWindow(),out ignored);
            uint ownThread=Native.GetCurrentThreadId(); bool attached=false;
            try {
                if(ownThread!=foregroundThread && foregroundThread!=0) attached=Native.AttachThreadInput(ownThread,foregroundThread,true);
                Native.ShowWindow(window,9); Native.SetForegroundWindow(window);
            } finally { if(attached) Native.AttachThreadInput(ownThread,foregroundThread,false); }
            return Native.IsForeground(window);
        }
        static Target GetTarget(Controller c,string automationId) { return UI(c,()=>c.Overlay.Targets.FirstOrDefault(t=>t.AutomationId==automationId)); }
        static void OpenHints(Controller c,IntPtr window) {
            UI(c,()=>FocusTestWindow(window));
            Thread.Sleep(150);
            if(UI(c,()=>c.Mode==Controller.ModeKind.Hints)) return;
            Send((ushort)Keys.ControlKey,(ushort)Keys.Menu,(ushort)Keys.Space);
            Wait(()=>UI(c,()=>c.Mode==Controller.ModeKind.Hints),8500,"hint overlay did not find controls; state="+UI(c,()=>c.Mode.ToString()));
        }
        static void Choose(Controller c,string id) {
            Target target=GetTarget(c,id);
            if(target==null) throw new Exception("Missing control: "+id+". Found: "+UI(c,()=>string.Join("; ",c.Overlay.Targets.Select(t=>t.AutomationId+"="+t.Name))));
            int completed=UI(c,()=>c.CompletedActions);
            bool persistent=UI(c,()=>c.Settings.KeepHintsOpen) && target.Action!="Focus";
            TypeCode(target.Label);
            Wait(()=>UI(c,()=>c.CompletedActions>completed),6500,"action did not finish: "+id);
            Wait(()=>UI(c,()=>c.Mode==(persistent?Controller.ModeKind.Hints:Controller.ModeKind.Idle)),9000,"unexpected hint mode after action: "+id);
        }
        static ActionResult Activate(ScanResult scan,Target target) {
            using(var worker=new WorkerJob()) return worker.Run<ActionResult>("--activate",new ActionRequest { Window=scan.Window, ProcessId=scan.ProcessId,Target=target },IntPtr.Zero,5000);
        }
        public static int Integration(string folder) {
            Directory.CreateDirectory(folder); log=Path.Combine(folder,"integration-test.txt"); File.WriteAllText(log,"KeyLens integration test"+Environment.NewLine);
            int exit=1; Process demo=null; var controller=new Controller(true);
            var launch=new System.Windows.Forms.Timer {Interval=200};
            launch.Tick+=delegate {
                launch.Stop(); launch.Dispose();
                Task.Run(delegate {
                    try {
                        Assert(controller.HotkeyReady,"global activation shortcut registered");
                        demo=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--demo \""+folder+"\"") { UseShellExecute=false });
                        Wait(()=>ReadMarker(folder,"ready")!="",5000,"practice window did not start");
                        var window=new IntPtr(long.Parse(ReadMarker(folder,"ready")));
                        expectedInputWindow=window;
                        UI(controller,()=>FocusTestWindow(window)); Thread.Sleep(200);
                        if(!Native.IsForeground(window)) {
                            try { System.Windows.Automation.AutomationElement.FromHandle(window).SetFocus(); } catch(Exception focusError) { File.AppendAllText(log,"Focus attempt: "+focusError.Message+Environment.NewLine); }
                            Thread.Sleep(200);
                        }
                        File.AppendAllText(log,"Practice: "+window+" visible="+Native.IsWindowVisible(window)+"; foreground="+Native.GetForegroundWindow()+" "+Native.Title(Native.GetForegroundWindow())+Environment.NewLine);
                        ScanResult scan;
                        using(var worker=new WorkerJob()) scan=worker.Run<ScanResult>("--scan",null,window,6000);
                        File.AppendAllText(log,"Scan result: "+(scan==null?"no response":scan.Targets.Count+" targets; "+scan.Error)+Environment.NewLine);
                        Assert(scan!=null && string.IsNullOrEmpty(scan.Error) && scan.Targets.Count>=7,"UI Automation discovers practice controls");
                        File.AppendAllText(log,string.Join(Environment.NewLine,scan.Targets.Select(t=>"  "+t.Label+"  "+t.AutomationId+"  "+t.Name+"  "+t.Action))+Environment.NewLine);
                        OpenHints(controller,window);
                        Assert(UI(controller,()=>controller.Overlay.Visible),"real keyboard shortcut opens overlay without stealing focus");
                        Assert(Native.IsForeground(window),"practice window retains keyboard focus");
                        var rectangle=Native.Bounds(window);
                        using(var bitmap=new Bitmap(rectangle.Width,rectangle.Height)) using(var graphics=Graphics.FromImage(bitmap)) {
                            graphics.CopyFromScreen(rectangle.Left,rectangle.Top,0,0,bitmap.Size); bitmap.Save(Path.Combine(folder,"overlay-preview.png"),ImageFormat.Png);
                        }
                        Choose(controller,"counterButton");
                        Wait(()=>ReadMarker(folder,"clicks")=="1",3000,"button hint did not activate counter");
                        Assert(true,"typing a hint invokes its button");
                        string repeatedLabel=GetTarget(controller,"counterButton").Label;
                        Choose(controller,"counterButton");
                        Wait(()=>ReadMarker(folder,"clicks")=="2",3000,"second selection required reopening hints");
                        Assert(GetTarget(controller,"counterButton").Label==repeatedLabel && UI(controller,()=>controller.Overlay.Visible),"hints stay open for repeated selections with stable labels");
                        Rectangle initialBounds=Native.Bounds(window);
                        Choose(controller,"Maximize");
                        Assert(Native.Bounds(window)!=initialBounds && UI(controller,()=>controller.Overlay.Bounds)==Rectangle.Intersect(Native.Bounds(window),SystemInformation.VirtualScreen),"maximizing refreshes hints to the new window bounds");
                        Target restore=GetTarget(controller,"Restore")??GetTarget(controller,"Maximize");
                        Choose(controller,restore.AutomationId);
                        Assert(Native.Bounds(window)==initialBounds,"restoring the window keeps hint mode active");
                        Choose(controller,"searchField");
                        Send((ushort)Keys.O); Send((ushort)Keys.K);
                        Wait(()=>ReadMarker(folder,"text")=="ok",3000,"typing did not reach focused text field");
                        Assert(true,"text-field hint focuses field and releases typing to the app");
                        OpenHints(controller,window); Choose(controller,"optionCheckbox");
                        Wait(()=>ReadMarker(folder,"checked")=="True",3000,"checkbox did not toggle");
                        Assert(true,"checkbox hint toggles its state");
                        UI(controller,()=>controller.Settings.KeepHintsOpen=false);
                        Choose(controller,"optionCheckbox");
                        Assert(UI(controller,()=>controller.Mode==Controller.ModeKind.Idle),"single-choice mode remains available in settings");
                        UI(controller,()=>controller.Settings.KeepHintsOpen=true);
                        OpenHints(controller,window);
                        var old=scan.Targets.First(t=>t.AutomationId=="changingButton");
                        Choose(controller,"changingButton");
                        Assert(UI(controller,()=>controller.Mode==Controller.ModeKind.Hints),"dynamic control activates and refreshes without leaving hints");
                        Wait(()=>ReadMarker(folder,"replaced")=="yes",3000,"dynamic button was not replaced");
                        var stale=Activate(scan,old);
                        Assert(stale!=null && !stale.Success,"a removed/replaced control is rejected");
                        OpenHints(controller,window);
                        string counterLabel=GetTarget(controller,"counterButton").Label;
                        Assert(GetTarget(controller,"dynamicReplacement")!=null,"new controls receive hints");
                        Native.PostMessage(window,0x8002,IntPtr.Zero,IntPtr.Zero);
                        Wait(()=>GetTarget(controller,"dynamicReplacement")==null,9000,"dynamic refresh did not remove a vanished control");
                        Assert(GetTarget(controller,"counterButton").Label==counterLabel,"automatic refresh preserves labels on unchanged controls");
                        Native.PostMessage(window,0x8001,IntPtr.Zero,IntPtr.Zero);
                        Wait(()=>GetTarget(controller,"dynamicReplacement")!=null,9000,"dynamic refresh did not add a new control");
                        Assert(true,"automatic refresh detects newly added controls");
                        Send((ushort)Keys.Escape);
                        Wait(()=>UI(controller,()=>controller.Mode==Controller.ModeKind.Idle),2000,"Escape did not close hints");
                        Assert(ReadMarker(folder,"clicks")=="2" && ReadMarker(folder,"text")=="ok","Escape cancels without clicking or leaking hint letters");
                        UI(controller,()=>controller.ShowHome()); Thread.Sleep(200);
                        var blocked=Activate(scan,scan.Targets.First(t=>t.AutomationId=="counterButton"));
                        Assert(blocked!=null && !blocked.Success && ReadMarker(folder,"clicks")=="2","actions are rejected after the foreground window changes");
                        UI(controller,()=>FocusTestWindow(window)); Thread.Sleep(150);
                        Send((ushort)Keys.ControlKey,(ushort)Keys.Menu,(ushort)Keys.G);
                        Wait(()=>UI(controller,()=>controller.Mode==Controller.ModeKind.Grid),2000,"grid shortcut failed");
                        Target button=scan.Targets.First(t=>t.AutomationId=="counterButton");
                        var center=new Point(button.X+button.Width/2,button.Y+button.Height/2);
                        for(int i=0;i<3;i++) {
                            string code=UI(controller,()=>controller.Overlay.Targets.First(t=>t.Bounds.Contains(center)).Label);
                            TypeCode(code); Thread.Sleep(120);
                        }
                        Send((ushort)Keys.Enter);
                        Wait(()=>ReadMarker(folder,"clicks")=="3",3000,"grid did not click the selected point");
                        Assert(true,"grid zoom and Enter produce a real click at the selected point");
                        File.AppendAllText(log,"ALL INTEGRATION TESTS PASSED"+Environment.NewLine); exit=0;
                    } catch(Exception ex) { File.AppendAllText(log,"FAIL  "+ex+Environment.NewLine); }
                    finally {
                        if(demo!=null) { try { demo.CloseMainWindow(); if(!demo.WaitForExit(1500)) demo.Kill(); } catch { } demo.Dispose(); }
                        UI(controller,()=>controller.Quit());
                    }
                });
            }; launch.Start();
            Application.Run(controller); controller.Dispose(); return exit;
        }
    }
}
