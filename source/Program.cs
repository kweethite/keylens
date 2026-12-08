using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

[assembly:System.Reflection.AssemblyTitle("KeyLens")]
[assembly:System.Reflection.AssemblyDescription("Keyboard hints for Windows")]
[assembly:System.Reflection.AssemblyVersion("0.2.0.0")]
namespace KeyLens {
    internal static class Program {
        [STAThread] static int Main(string[] args) {
            Native.SetDpi();
            if(args.Length>=3 && (args[0]=="--scan" || args[0]=="--activate")) return AutomationWorker.Run(args);
            if(args.Length>=2 && args[0]=="--self-test") return Tests.SelfTest(args[1]);
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if(args.Length>0 && args[0]=="--demo") { Application.Run(new PracticeForm(args.Length>1?args[1]:null)); return 0; }
            if(args.Length>=2 && args[0]=="--integration-test") return Tests.Integration(args[1]);
            bool created;
            using(var mutex=new Mutex(true,"Local\\KeyLens.Portable.v1",out created)) {
                if(!created) { MessageBox.Show("KeyLens is already running.\n\nPress Ctrl + Alt + K to open help and settings.","KeyLens",MessageBoxButtons.OK,MessageBoxIcon.Information); return 0; }
                Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e) {
                    MessageBox.Show("KeyLens encountered a problem and will close. Start it again to reconnect the shortcuts.","KeyLens",MessageBoxButtons.OK,MessageBoxIcon.Error); Application.Exit();
                };
                using(var controller=new Controller(false)) {
                    if(controller.Settings.ShowWelcome || !controller.HotkeyReady || controller.RegistrationMessage!=null) controller.ShowHome();
                    Application.Run(controller);
                }
            }
            return 0;
        }
    }
}
