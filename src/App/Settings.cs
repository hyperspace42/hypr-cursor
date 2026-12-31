using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Hypr
{
    public sealed class Settings
    {
        public double size=8, trailSize=15, hoverSize=110, gap=3, edge=1.3, diskSize=20, backing=25;
        public double duration=400, spring=45, stretch=50, scrollSize=100;
        public string feel="elastic";
        public string language="ru";
        public double dotDeform=100,otherDeform=150;
        public int followDelay=65;
        public bool adaptiveOn,gamePause=true,batterySaver,coveredDot,hideScreenshots=true,hideVideo,checkUpdates=true;
        public string[] excluded=new string[0];
        internal Dictionary<string,Presets.Item> profiles;
        internal Dictionary<string,string[]> muted;
        public int hotkeyMods=7,hotkeyKey=70;
        public bool browserZoomOn=true,historyOn=true,sliderOn=true;
        public bool saveOn=true,weightOn=true;
        public bool findOn=true,ctrlDragOn=true,volumeOn=true;
        public bool systemZoomOn=true,linkDragOn=true,shortcutsOn=true,mediaOn=true;
        public bool navigationOn=true,languageOn=true,capsOn=true;
        public int typingChoice;
        public int typingThreshold=4, typingStartDelay, typingDelay=500, sleepDelay=10;
        public bool context=true, diskOn=true, shadowOn, liveHalo, ripple=true, followRipple, enabled=true, hotkeyOn=true, light;
        public bool aeOn=true, prOn=true;
        public bool releaseOn=true, pickOn=true, penOn=true;
        public bool browserOpenOn=true, browserCloseOn=true, browserSwitchOn=true, browserLoadOn=true, browserVideoOn=true;
        public bool longPressOn=true, busyOn=true, workingOn=true;
        public bool sleepOn=true, wakeOn=true, idleOn=true;
        public Dictionary<string,string> bindings=new Dictionary<string,string>();
        public string color="#161616", accent="#ff7166", diskColor="#959595", outline="auto";
        [ScriptIgnore] public bool reduced;

        internal string T(string en,string ru) { return language=="ru" ? ru : en; }
        double Limit(double n, double min, double max)
        {
            if (double.IsNaN(n) || double.IsInfinity(n)) throw new FormatException(T("Invalid number","Некорректное число"));
            return Math.Min(max, Math.Max(min,n));
        }
        static string Hex(string hex, string fallback)
        {
            if (hex == null || hex.Length != 7 || hex[0] != '#') return fallback;
            for (int i=1;i<7;i++) if (!Uri.IsHexDigit(hex[i])) return fallback;
            return hex;
        }
        internal Settings Validate()
        {
            if (language!="ru") language="en";
            if(hotkeyMods<0 || hotkeyMods>7 || hotkeyKey==123 ||
                !(hotkeyKey>=112 && hotkeyKey<=135 || hotkeyMods!=0 &&
                  (hotkeyKey>=48 && hotkeyKey<=57 || hotkeyKey>=65 && hotkeyKey<=90 || hotkeyKey>=96 && hotkeyKey<=105)))
                throw new FormatException(T("Use Ctrl, Alt, Shift or a function key other than F12","Выбери сочетание с Ctrl, Alt, Shift или функциональную клавишу, кроме F12"));
            size=Limit(size,5,20); trailSize=Limit(trailSize,0,48); hoverSize=Limit(hoverSize,85,230);
            gap=Limit(gap,1,12); edge=Limit(edge,0,2); diskSize=Limit(diskSize,8,64);
            backing=Limit(backing,0,100); duration=Limit(duration,200,1100); spring=Limit(spring,0,100);
            stretch=Limit(stretch,0,100); scrollSize=Limit(scrollSize,65,120);
            dotDeform=Limit(dotDeform,0,150); otherDeform=Limit(otherDeform,0,150);
            followDelay=5*(int)Math.Round(Limit(followDelay,0,150)/5);
            if(feel!="soft" && feel!="precise")feel="elastic";
            if(excluded==null)excluded=new string[0];
            if(excluded.Length>64)throw new FormatException(T("You can exclude up to 64 apps","Не больше 64 исключений"));
            foreach(var exe in excluded)CheckExe(exe);
            typingChoice=(int)Limit(typingChoice,0,2);
            typingThreshold=(int)Limit(typingThreshold,1,10);
            typingStartDelay=50*(int)Math.Round(Limit(typingStartDelay,0,2000)/50,MidpointRounding.AwayFromZero);
            typingDelay=50*(int)Math.Round(Limit(typingDelay,200,3000)/50,MidpointRounding.AwayFromZero);
            sleepDelay=(int)Limit(sleepDelay,1,60);
            color=Hex(color,"#161616"); accent=Hex(accent,"#ff7166"); diskColor=Hex(diskColor,"#959595");
            outline=Hex(outline,"auto");
            if (bindings==null) bindings=new Dictionary<string,string>();
            foreach (var pair in bindings)
                if (!AdobeCatalog.Valid(pair.Key,pair.Value)) throw new FormatException(T("Unknown cursor mapping","Неизвестная привязка курсора"));
            return this;
        }
        internal void CheckExe(string exe)
        {
            if(string.IsNullOrWhiteSpace(exe) || exe.Length>220 || exe.Length<=4 ||
                !exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || exe.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new FormatException(T("Enter the app file name with its .exe extension","Укажи имя файла приложения с расширением .exe"));
        }
        internal Settings Bind(string kind,string fingerprint)
        {
            Settings copy=(Settings)MemberwiseClone();
            copy.bindings=new Dictionary<string,string>(bindings);
            foreach (var pair in bindings)
                if (pair.Key[0]==kind[0] && pair.Value==fingerprint) copy.bindings.Remove(pair.Key);
            if (fingerprint==null) copy.bindings.Remove(kind);
            else copy.bindings[kind]=fingerprint;
            return copy.Validate();
        }
        internal Settings Copy() { return (Settings)MemberwiseClone(); }
        internal Settings Toggle()
        {
            Settings result=Copy();
            result.enabled=!enabled;
            return result;
        }
    }

    internal sealed class Preferences
    {
        internal readonly string folder, file;
        internal readonly JavaScriptSerializer json = new JavaScriptSerializer { RecursionLimit=8 };
        internal Preferences(string path)
        {
            folder=path; file=Path.Combine(path,"settings.json");
            Directory.CreateDirectory(path);
        }
        internal Settings Load()
        {
            if (!File.Exists(file)) return new Settings();
            if (new FileInfo(file).Length>131072) throw new InvalidDataException("The settings file is too large.");
            var data=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(file));
            if (data==null) throw new InvalidDataException("The settings file is empty.");
            // Existing installations used Russian before there was a language switch.
            if (!data.ContainsKey("language")) data["language"]="ru";
            object capture;
            if (data.TryGetValue("hideCapture",out capture))
            {
                if (!data.ContainsKey("hideScreenshots")) data["hideScreenshots"]=capture;
                if (!data.ContainsKey("hideVideo")) data["hideVideo"]=capture;
                data.Remove("hideCapture");
            }
            bool legacy=data.Remove("linkChoice");
            data.Remove("selectionOn"); // Retired in 1.0.9. Preserve every other saved preference.
            data.Remove("fastScrollOn");
            data.Remove("profile");
            data.Remove("textChoice");
            data.Remove("keyEffectsOn");
            data.Remove("selectAllOn");
            data.Remove("cutOn");
            data.Remove("sparks");
            var settings=json.ConvertToType<Settings>(data);
            if (settings.bindings!=null)
            {
                foreach (string key in new List<string>(settings.bindings.Keys))
                {
                    string value=settings.bindings[key];
                    if (AdobeCatalog.Valid(key,value)) continue;
                    settings.bindings.Remove(key);
                    if (key.Length<=2) continue;
                    string app=key.Substring(0,2), replacement=AdobeTools.Kind(app,key.Substring(2));
                    if (AdobeCatalog.Valid(replacement,value) && replacement!=app+"Select" && !settings.bindings.ContainsKey(replacement))
                        settings.bindings[replacement]=value;
                }
            }
            if (legacy && settings.hoverSize==160) settings.hoverSize=100;
            return settings.Validate();
        }
        internal void Save(Settings s)
        {
            Write(file,json.Serialize(s));
        }
        internal static void Write(string file,string contents)
        {
            string temp=file+".tmp";
            File.WriteAllText(temp,contents,new UTF8Encoding(false));
            if (!File.Exists(file)) { File.Move(temp,file); return; }
            // A short-lived reader can prevent Windows from replacing the previous file.
            for (int attempt=0;;attempt++)
            {
                try { File.Replace(temp,file,null); return; }
                catch (IOException ex)
                {
                    int code=ex.HResult & 0xffff;
                    if (attempt>=3 || (code!=32 && code!=33 && code!=1175) || !File.Exists(temp)) throw;
                    System.Threading.Thread.Sleep(8<<attempt);
                }
            }
        }
    }

    internal sealed class Startup
    {
        internal const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run", Name="hypr Cursor";
        readonly string key;
        internal readonly string command;
        internal Startup(string path, string exe)
        {
            key=path;
            command="\""+exe+"\" --startup";
        }
        internal bool Active
        {
            get
            {
                using (RegistryKey k=Registry.CurrentUser.OpenSubKey(key))
                    return k!=null && String.Equals(k.GetValue(Name) as string,command,StringComparison.OrdinalIgnoreCase);
            }
            set
            {
                using (RegistryKey k=Registry.CurrentUser.CreateSubKey(key))
                {
                    if (value) k.SetValue(Name,command,RegistryValueKind.String);
                    else k.DeleteValue(Name,false);
                }
            }
        }
    }
}
