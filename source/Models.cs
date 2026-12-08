using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace KeyLens {
    public class Target {
        public string Id, Name, AutomationId, ClassName, Action, Label;
        public int ControlType, ProcessId, X, Y, Width, Height;
        [XmlIgnore] public Rectangle Bounds { get { return new Rectangle(X, Y, Width, Height); } }
    }
    public class ScanResult {
        public long Window;
        public int ProcessId;
        public string Title, Error;
        public List<Target> Targets = new List<Target>();
        public bool Truncated;
    }
    public class ActionRequest {
        public long Window;
        public int ProcessId;
        public Target Target;
    }
    public class ActionResult { public bool Success; public bool TypingReady; public string Message; }
    public class Preferences {
        public int ShortcutIndex = 0;
        public bool ShowWelcome = true;
        public bool KeepHintsOpen = true;
        public int HintSizeIndex = 0;
        public static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyLens");
        public static Preferences Load() {
            try { return XmlFiles.Read<Preferences>(Path.Combine(DirectoryPath, "settings.xml")); }
            catch { return new Preferences(); }
        }
        public void Save() {
            Directory.CreateDirectory(DirectoryPath);
            XmlFiles.Write(Path.Combine(DirectoryPath, "settings.xml"), this);
        }
    }
    public static class XmlFiles {
        public static void Write<T>(string path, T value) {
            using (var writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false)))
                new XmlSerializer(typeof(T)).Serialize(writer, value);
        }
        public static T Read<T>(string path) {
            using (var reader = new StreamReader(path)) return (T)new XmlSerializer(typeof(T)).Deserialize(reader);
        }
    }
    public static class Hints {
        // Home-row characters are first. Equal-length codes prevent prefix ambiguity.
        public const string Alphabet = "ASDFGHJKLQWERTYUIOPZXCVBNM";
        public static List<string> Codes(int count) {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            int length = 1; long capacity = Alphabet.Length;
            while (capacity < count) { length++; capacity *= Alphabet.Length; }
            var result = new List<string>();
            for (int i = 0; i < count; i++) {
                int n = i; char[] value = new char[length];
                for (int p = length - 1; p >= 0; p--) { value[p] = Alphabet[n % Alphabet.Length]; n /= Alphabet.Length; }
                result.Add(new string(value));
            }
            return result;
        }
        public static void Assign(List<Target> targets) {
            targets.Sort(delegate(Target a, Target b) { int row = a.Y.CompareTo(b.Y); return row == 0 ? a.X.CompareTo(b.X) : row; });
            var codes = Codes(targets.Count);
            for (int i = 0; i < targets.Count; i++) targets[i].Label = codes[i];
        }
        public static List<Target> Grid(Rectangle area, int columns, int rows) {
            var result = new List<Target>();
            for (int y = 0; y < rows; y++) for (int x = 0; x < columns; x++) {
                int left = area.Left + area.Width * x / columns, top = area.Top + area.Height * y / rows;
                int right = area.Left + area.Width * (x + 1) / columns, bottom = area.Top + area.Height * (y + 1) / rows;
                result.Add(new Target { X = left, Y = top, Width = right - left, Height = bottom - top, Action = "Grid" });
            }
            Assign(result); return result;
        }
    }
}
