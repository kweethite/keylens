using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

namespace KeyLens {
    internal static class AutomationWorker {
        static readonly AutomationProperty[] Properties = {
            AutomationElement.NameProperty, AutomationElement.AutomationIdProperty,
            AutomationElement.ClassNameProperty, AutomationElement.ControlTypeProperty,
            AutomationElement.ProcessIdProperty, AutomationElement.BoundingRectangleProperty,
            AutomationElement.IsOffscreenProperty, AutomationElement.IsEnabledProperty,
            AutomationElement.IsKeyboardFocusableProperty, AutomationElement.RuntimeIdProperty,
            AutomationElement.IsInvokePatternAvailableProperty, AutomationElement.IsTogglePatternAvailableProperty,
            AutomationElement.IsSelectionItemPatternAvailableProperty, AutomationElement.IsExpandCollapsePatternAvailableProperty
        };
        static object Read(AutomationElement e, AutomationProperty p) { return e.GetCachedPropertyValue(p); }
        static bool Flag(AutomationElement e, AutomationProperty p) { object v = Read(e,p); return v is bool && (bool)v; }
        static string Text(AutomationElement e, AutomationProperty p) { return Read(e,p) as string ?? ""; }
        static string Id(AutomationElement e) {
            var id = Read(e,AutomationElement.RuntimeIdProperty) as int[];
            return id == null ? "" : string.Join(",", id.Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray());
        }
        static AutomationElementCollection Elements(IntPtr window) {
            var root = AutomationElement.FromHandle(window);
            var cache = new CacheRequest();
            cache.TreeScope = TreeScope.Element;
            foreach(var property in Properties) cache.Add(property);
            using(cache.Activate()) return root.FindAll(TreeScope.Descendants,
                new AndCondition(Automation.ControlViewCondition,
                    new PropertyCondition(AutomationElement.IsOffscreenProperty,false),
                    new PropertyCondition(AutomationElement.IsEnabledProperty,true)));
        }
        static string ActionFor(AutomationElement e, ControlType type) {
            if (type == ControlType.Edit) return "Focus";
            if (type == ControlType.CheckBox && Flag(e,AutomationElement.IsTogglePatternAvailableProperty)) return "Toggle";
            if (type == ControlType.ComboBox && Flag(e,AutomationElement.IsExpandCollapsePatternAvailableProperty)) return "Expand";
            if (Flag(e,AutomationElement.IsInvokePatternAvailableProperty)) return "Invoke";
            if (Flag(e,AutomationElement.IsSelectionItemPatternAvailableProperty)) return "Select";
            if (Flag(e,AutomationElement.IsTogglePatternAvailableProperty)) return "Toggle";
            if (Flag(e,AutomationElement.IsExpandCollapsePatternAvailableProperty)) return "Expand";
            if (type == ControlType.Button || type == ControlType.Hyperlink || type == ControlType.MenuItem || type == ControlType.SplitButton) return "Click";
            if (Flag(e,AutomationElement.IsKeyboardFocusableProperty) && type != ControlType.Window && type != ControlType.Pane && type != ControlType.Document && type != ControlType.MenuBar)
                return "Focus";
            return null;
        }
        static Rectangle Box(System.Windows.Rect rect) {
            if(rect.IsEmpty || double.IsInfinity(rect.Width) || double.IsNaN(rect.X)) return Rectangle.Empty;
            return Rectangle.FromLTRB((int)Math.Floor(rect.Left),(int)Math.Floor(rect.Top),(int)Math.Ceiling(rect.Right),(int)Math.Ceiling(rect.Bottom));
        }
        public static ScanResult Scan(IntPtr window) {
            var result = new ScanResult { Window=window.ToInt64(), ProcessId=Native.Pid(window), Title=Native.Title(window) };
            if(!Native.IsForeground(window)) { result.Error="The active window changed. Open hints again."; return result; }
            Rectangle windowBounds = Rectangle.Intersect(Native.Bounds(window), System.Windows.Forms.SystemInformation.VirtualScreen);
            var elements = Elements(window);
            var seen = new HashSet<string>();
            foreach(AutomationElement element in elements) {
                try {
                    var type = Read(element,AutomationElement.ControlTypeProperty) as ControlType;
                    string action = ActionFor(element,type);
                    if(action == null) continue;
                    Rectangle bounds = Box((System.Windows.Rect)Read(element,AutomationElement.BoundingRectangleProperty));
                    Rectangle visible = Rectangle.Intersect(bounds,windowBounds);
                    if(visible.Width < 3 || visible.Height < 3) continue;
                    string id = Id(element);
                    if(id.Length == 0 || !seen.Add(id)) continue;
                    // Avoid elements in the current window that are covered by a different window.
                    if(!Native.PointBelongsTo(window,visible.Left+visible.Width/2,visible.Top+visible.Height/2)) continue;
                    result.Targets.Add(new Target {
                        Id=id, Name=Text(element,AutomationElement.NameProperty),
                        AutomationId=Text(element,AutomationElement.AutomationIdProperty),
                        ClassName=Text(element,AutomationElement.ClassNameProperty),
                        ControlType=type.Id, ProcessId=(int)Read(element,AutomationElement.ProcessIdProperty),
                        X=visible.X,Y=visible.Y,Width=visible.Width,Height=visible.Height,Action=action
                    });
                    if(result.Targets.Count >= 1500) { result.Truncated=true; break; }
                } catch(ElementNotAvailableException) { } catch(InvalidOperationException) { }
            }
            if(!Native.IsForeground(window)) { result.Targets.Clear(); result.Error="The active window changed. Open hints again."; }
            Hints.Assign(result.Targets);
            return result;
        }
        public static ActionResult Activate(ActionRequest request) {
            var window = new IntPtr(request.Window);
            if(!Native.IsForeground(window) || Native.Pid(window) != request.ProcessId)
                return new ActionResult { Message="The active window changed. Nothing was activated." };
            foreach(AutomationElement element in Elements(window)) {
                if(Id(element) != request.Target.Id) continue;
                var current = element.Current;
                if(current.Name != request.Target.Name || current.AutomationId != request.Target.AutomationId ||
                    current.ControlType.Id != request.Target.ControlType || current.ClassName != request.Target.ClassName ||
                    current.ProcessId != request.Target.ProcessId || !current.IsEnabled || current.IsOffscreen)
                    return new ActionResult { Message="That control changed. Refresh hints and try again." };
                Rectangle box = Box(current.BoundingRectangle);
                Rectangle visible = Rectangle.Intersect(box,Native.Bounds(window));
                if(visible.Width<3 || visible.Height<3 || !Native.IsForeground(window))
                    return new ActionResult { Message="That control is no longer visible." };
                int cx = visible.Left+visible.Width/2, cy=visible.Top+visible.Height/2;
                if(!Native.PointBelongsTo(window,cx,cy))
                    return new ActionResult { Message="Another window covers that control. Nothing was activated." };
                string priorFocus="";
                try { var before=AutomationElement.FocusedElement; if(before!=null) priorFocus=string.Join(",",before.GetRuntimeId()); } catch { }
                object pattern;
                switch(request.Target.Action) {
                    case "Focus": element.SetFocus(); break;
                    case "Invoke":
                        if(!element.TryGetCurrentPattern(InvokePattern.Pattern,out pattern)) return Changed();
                        ((InvokePattern)pattern).Invoke(); break;
                    case "Toggle":
                        if(!element.TryGetCurrentPattern(TogglePattern.Pattern,out pattern)) return Changed();
                        ((TogglePattern)pattern).Toggle(); break;
                    case "Select":
                        if(!element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern)) return Changed();
                        ((SelectionItemPattern)pattern).Select(); break;
                    case "Expand":
                        if(!element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out pattern)) return Changed();
                        var expand = (ExpandCollapsePattern)pattern;
                        if(expand.Current.ExpandCollapseState == ExpandCollapseState.Expanded) expand.Collapse(); else expand.Expand();
                        break;
                    case "Click":
                        System.Windows.Point point;
                        if(!element.TryGetClickablePoint(out point) || !Native.Click(window,(int)point.X,(int)point.Y))
                            return new ActionResult { Message="This control cannot be clicked here. Try grid mode." };
                        break;
                    default: return Changed();
                }
                bool typingReady=request.Target.Action=="Focus";
                try {
                    var focused=AutomationElement.FocusedElement;
                    if(focused!=null && focused.Current.ControlType==ControlType.Edit && string.Join(",",focused.GetRuntimeId())!=priorFocus) typingReady=true;
                } catch(ElementNotAvailableException) { } catch(InvalidOperationException) { }
                return new ActionResult { Success=true, TypingReady=typingReady, Message="Done" };
            }
            return new ActionResult { Message="That control disappeared. Refresh hints and try again." };
        }
        static ActionResult Changed() { return new ActionResult { Message="This control changed. Refresh hints and try again." }; }
        public static int Run(string[] args) {
            int exit=0;
            var thread = new Thread(delegate() {
                try {
                    if(args[0]=="--scan") XmlFiles.Write(args[2],Scan(new IntPtr(long.Parse(args[1],CultureInfo.InvariantCulture))));
                    else XmlFiles.Write(args[2],Activate(XmlFiles.Read<ActionRequest>(args[1])));
                } catch(Exception ex) {
                    string message = ex is UnauthorizedAccessException ? "Windows blocked access to this app. Try an ordinary, non-admin window." : "This app did not expose usable controls. Try grid mode.";
                    try {
                        if(args[0]=="--scan") XmlFiles.Write(args[2],new ScanResult { Error=message });
                        else XmlFiles.Write(args[2],new ActionResult { Message=message });
                    } catch { }
                    exit=1;
                }
            });
            thread.SetApartmentState(ApartmentState.MTA); thread.Start(); thread.Join(); return exit;
        }
    }
    internal sealed class WorkerJob : IDisposable {
        readonly object sync = new object();
        Process process; bool cancelled;
        public void Cancel() {
            lock(sync) { cancelled=true; try { if(process!=null && !process.HasExited) process.Kill(); } catch { } }
        }
        public T Run<T>(string mode, object request, IntPtr window, int timeout) where T:class {
            string folder=Path.Combine(Preferences.DirectoryPath,"Temp"); Directory.CreateDirectory(folder);
            string token=Guid.NewGuid().ToString("N"), input=Path.Combine(folder,token+".request.xml"), output=Path.Combine(folder,token+".result.xml");
            try {
                string argument;
                if(request!=null) { XmlFiles.Write(input,(ActionRequest)request); argument="\""+input+"\""; }
                else argument=window.ToInt64().ToString(CultureInfo.InvariantCulture);
                var info = new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,mode+" "+argument+" \""+output+"\"") {
                    UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden
                };
                lock(sync) { if(cancelled) return null; process=Process.Start(info); }
                if(!process.WaitForExit(timeout)) { Cancel(); return null; }
                lock(sync) { if(cancelled) return null; }
                if(!File.Exists(output)) return null;
                return XmlFiles.Read<T>(output);
            } catch { return null; }
            finally {
                lock(sync) { if(process!=null) { try { if(!process.HasExited) process.Kill(); process.WaitForExit(500); } catch { } process.Dispose(); process=null; } }
                try { File.Delete(input); File.Delete(output); } catch { }
            }
        }
        public void Dispose() { Cancel(); }
    }
}
