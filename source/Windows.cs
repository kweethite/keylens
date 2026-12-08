using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KeyLens {
    internal sealed class HomeForm : Form {
        readonly Controller controller;
        public HomeForm(Controller owner) {
            controller=owner; Text="KeyLens"; ClientSize=new Size(700,660); MinimumSize=new Size(716,699);
            StartPosition=FormStartPosition.CenterScreen; BackColor=Theme.Background; ForeColor=Theme.Text;
            Font=new Font("Segoe UI",10); AutoScaleMode=AutoScaleMode.Dpi; Icon=Theme.MakeIcon(); MaximizeBox=false;
            Controls.Add(Theme.Label("KEYLENS",32,28,600,24,11,Theme.Accent,true));
            Controls.Add(Theme.Label("Point with your keyboard.",30,68,650,50,27,Theme.Text,true));
            Controls.Add(Theme.Label("Short labels. Direct actions. Your hands stay on the keys.",32,126,630,30,11,Theme.Muted));
            var card=new Panel { Location=new Point(32,178), Size=new Size(636,118), BackColor=Theme.Panel };
            card.Controls.Add(Theme.Label("1   Show hints",18,16,190,25,12,Theme.Text,true));
            card.Controls.Add(Theme.Label("Your shortcut below",18,51,190,45,10,Theme.Muted));
            card.Controls.Add(Theme.Label("2   Type a label",228,16,190,25,12,Theme.Text,true));
            card.Controls.Add(Theme.Label("A, S, AA, AS...",228,51,190,45,10,Theme.Accent,true));
            card.Controls.Add(Theme.Label("3   Keep working",436,16,182,25,12,Theme.Text,true));
            card.Controls.Add(Theme.Label("Pick again, or Esc to exit",436,51,182,45,10,Theme.Muted)); Controls.Add(card);
            Controls.Add(Theme.Label("SHOW HINTS",32,322,190,22,9,Theme.Muted,true));
            var shortcuts=new ComboBox { Location=new Point(32,350),Size=new Size(280,30),DropDownStyle=ComboBoxStyle.DropDownList,
                BackColor=Theme.Panel,ForeColor=Theme.Text,AccessibleName="Show hints shortcut" };
            shortcuts.Items.AddRange(Controller.ShortcutNames); shortcuts.SelectedIndex=controller.Settings.ShortcutIndex; Controls.Add(shortcuts);
            var status=Theme.Label(controller.RegistrationMessage??"Ready. Works on the window you are using.",32,389,630,30,9,controller.HotkeyReady?Theme.Muted:Color.Salmon);
            Controls.Add(status); bool updating=false;
            shortcuts.SelectedIndexChanged+=delegate {
                if(updating) return;
                if(controller.RegisterShortcut(shortcuts.SelectedIndex)) {
                    try { controller.Settings.Save(); status.Text="Saved. Press "+controller.ShortcutName+" in any ordinary app."; status.ForeColor=Theme.Muted; }
                    catch { status.Text="Shortcut changed for this session. Settings could not be saved."; }
                } else {
                    status.Text=controller.RegistrationMessage; status.ForeColor=Color.Salmon;
                    updating=true; shortcuts.SelectedIndex=controller.Settings.ShortcutIndex; updating=false;
                }
            };
            Controls.Add(Theme.Label("Ctrl + Alt + G   Grid mode",340,342,315,25,10,Theme.Text));
            Controls.Add(Theme.Label("Ctrl + Alt + K   Help and settings",340,369,315,25,10,Theme.Text));
            var continuous=new CheckBox { Text="Keep hints open after button actions",Location=new Point(32,427),Size=new Size(420,28),Checked=controller.Settings.KeepHintsOpen,ForeColor=Theme.Text };
            continuous.CheckedChanged+=delegate { controller.Settings.KeepHintsOpen=continuous.Checked; try { controller.Settings.Save(); } catch { status.Text="Changed for this session. Settings could not be saved."; } }; Controls.Add(continuous);
            Controls.Add(Theme.Label("HINT SIZE",460,425,200,20,9,Theme.Muted,true));
            var sizes=new ComboBox {Location=new Point(460,451),Size=new Size(208,30),DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Theme.Panel,ForeColor=Theme.Text,AccessibleName="Hint label size"};
            sizes.Items.AddRange(new object[]{"Small","Medium","Large"}); sizes.SelectedIndex=controller.Settings.HintSizeIndex;
            sizes.SelectedIndexChanged+=delegate { controller.Settings.HintSizeIndex=sizes.SelectedIndex; controller.Overlay.HintSizeIndex=sizes.SelectedIndex; controller.Overlay.Invalidate(); try { controller.Settings.Save(); } catch { status.Text="Changed for this session. Settings could not be saved."; } }; Controls.Add(sizes);
            var start=new CheckBox { Text="Show this guide when KeyLens starts", Location=new Point(32,463),Size=new Size(420,28),Checked=controller.Settings.ShowWelcome,ForeColor=Theme.Muted };
            start.CheckedChanged+=delegate { controller.Settings.ShowWelcome=start.Checked; try { controller.Settings.Save(); } catch { } }; Controls.Add(start);
            Controls.Add(Theme.Label("Selecting a text field hides hints so you can type normally.",32,505,635,24,9,Theme.Muted));
            var practice=Theme.Button("Open practice window",32,549,235,true); practice.Click+=delegate { controller.OpenDemo(); }; Controls.Add(practice);
            var background=Theme.Button("Run in background",282,549,220,false); background.Click+=delegate { Close(); controller.Notify("Ready. Press "+controller.ShortcutName+" to show labels."); }; Controls.Add(background);
            var quit=Theme.Button("Quit",517,549,151,false); quit.Click+=delegate { controller.Quit(); }; Controls.Add(quit);
            Controls.Add(Theme.Label("Esc cancels hints.  /  F5 refreshes.  /  Space opens grid mode.",32,611,635,24,9,Theme.Muted));
            AcceptButton=practice;
        }
    }
    internal sealed class PracticeForm : Form {
        readonly string reportFolder;
        int count;
        Button changing;
        Label changeStatus;
        public PracticeForm(string report) {
            reportFolder=report; Text="KeyLens Practice"; Name="KeyLensPractice"; ClientSize=new Size(840,620);
            StartPosition=FormStartPosition.CenterScreen; BackColor=Theme.Background; ForeColor=Theme.Text;
            AutoScaleMode=AutoScaleMode.Dpi; Font=new Font("Segoe UI",10); Icon=Theme.MakeIcon();
            Controls.Add(Theme.Label("THE PRACTICE ROOM",28,24,720,24,10,Theme.Accent,true));
            Controls.Add(Theme.Label("Try a screen full of possibilities.",26,61,790,46,23,Theme.Text,true));
            Controls.Add(Theme.Label("Hints stay open after buttons. Choose a text field to type; press Esc to exit.",28,116,790,30,10,Theme.Muted));
            Controls.Add(Theme.Label("A button",28,172,330,23,11,Theme.Text,true));
            var counter=Theme.Button("Count a click",28,205,230,true); counter.Name="counterButton"; Controls.Add(counter);
            var countLabel=Theme.Label("Clicks: 0",275,216,180,25,11,Theme.Muted); Controls.Add(countLabel);
            counter.Click+=delegate { count++; countLabel.Text="Clicks: "+count; Record("clicks",count.ToString()); };
            Controls.Add(Theme.Label("A text field",28,275,300,24,11,Theme.Text,true));
            var input=new TextBox { Name="searchField",AccessibleName="Practice text field",Location=new Point(28,310),Size=new Size(355,30),BackColor=Theme.Panel,ForeColor=Theme.Text,BorderStyle=BorderStyle.FixedSingle };
            input.TextChanged+=delegate { Record("text",input.Text); }; Controls.Add(input);
            var check=new CheckBox { Name="optionCheckbox", Text="Turn on the sample option",Location=new Point(28,365),Size=new Size(370,30),ForeColor=Theme.Text };
            check.CheckedChanged+=delegate { Record("checked",check.Checked.ToString()); }; Controls.Add(check);
            var combo=new ComboBox { Name="choiceBox",AccessibleName="Sample choice",Location=new Point(28,416),Size=new Size(355,30),DropDownStyle=ComboBoxStyle.DropDownList };
            combo.Items.AddRange(new object[]{"Choose an option","First option","Second option"}); combo.SelectedIndex=0; Controls.Add(combo);
            Controls.Add(Theme.Label("A changing page",450,172,340,24,11,Theme.Text,true));
            changing=Theme.Button("Replace this button",450,205,355,false); changing.Name="changingButton";
            changing.Click+=delegate { ReplaceButton(); }; Controls.Add(changing);
            changeStatus=Theme.Label("The new control gets its own hint.",450,263,355,52,10,Theme.Muted); Controls.Add(changeStatus);
            var remove=Theme.Button("Remove the dynamic button",450,330,355,false); remove.Name="removeButton";
            remove.Click+=delegate { if(changing!=null) { Controls.Remove(changing); changing.Dispose(); changing=null; } changeStatus.Text="Removed. Existing hints will refresh."; Record("removed","yes"); }; Controls.Add(remove);
            var reset=Theme.Button("Reset dynamic button",450,389,355,false); reset.Name="resetButton";
            reset.Click+=delegate { if(changing==null) ReplaceButton(); }; Controls.Add(reset);
            var footer=new Panel {Location=new Point(28,485),Size=new Size(777,100),BackColor=Theme.Panel};
            footer.Controls.Add(Theme.Label("GRID MODE",18,13,700,23,10,Theme.Accent,true));
            footer.Controls.Add(Theme.Label("Ctrl + Alt + G  →  type a region label to zoom  →  Enter to click",18,43,745,25,10,Theme.Text));
            footer.Controls.Add(Theme.Label("Arrow keys move the crosshair by 1 pixel. Hold Shift for 10 pixels. Esc cancels.",18,72,745,22,9,Theme.Muted)); Controls.Add(footer);
            Shown+=delegate { Native.SetForegroundWindow(Handle); Record("ready",Handle.ToInt64().ToString()); };
        }
        void ReplaceButton() {
            if(changing!=null) { Controls.Remove(changing); changing.Dispose(); }
            changing=Theme.Button("New dynamic button",450,205,355,true); changing.Name="dynamicReplacement";
            changing.Click+=delegate { changeStatus.Text="You activated the new control."; Record("dynamic","clicked"); }; Controls.Add(changing);
            changeStatus.Text="Replaced. Watch the hints update, or press F5."; Record("replaced","yes");
        }
        protected override void WndProc(ref Message message) {
            // Commands used only by the built-in integration test's own practice window.
            if(reportFolder!=null && message.Msg==0x8001) ReplaceButton();
            if(reportFolder!=null && message.Msg==0x8002) {
                if(changing!=null) { Controls.Remove(changing); changing.Dispose(); changing=null; }
                Record("removed","yes");
            }
            base.WndProc(ref message);
        }
        void Record(string name,string value) {
            if(string.IsNullOrEmpty(reportFolder)) return;
            try { Directory.CreateDirectory(reportFolder); File.WriteAllText(Path.Combine(reportFolder,name+".txt"),value); } catch { }
        }
    }
}
