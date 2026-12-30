using System;
using System.IO;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Hypr
{
    // A portable style may never change OS integration, activation or local application bindings.
    internal sealed class Presets
    {
        public sealed class Item
        {
            public string format,name;
            public Dictionary<string,object> style;
            public List<string> apps=new List<string>();
        }
        const string Format="hypr-cursor/1";
        static readonly string[] Fields=("size trailSize hoverSize gap edge diskSize backing duration spring stretch followDelay scrollSize "+
            "typingChoice typingThreshold typingStartDelay typingDelay sleepDelay color accent diskColor outline "+
            "feel dotDeform otherDeform adaptiveOn context diskOn shadowOn ripple followRipple releaseOn pickOn penOn browserOpenOn browserCloseOn "+
            "browserSwitchOn browserLoadOn browserVideoOn browserZoomOn historyOn saveOn weightOn cutOn sliderOn longPressOn "+
            "busyOn workingOn sleepOn wakeOn idleOn selectAllOn findOn ctrlDragOn volumeOn navigationOn languageOn capsOn").Split(' ');
        readonly JavaScriptSerializer json;
        readonly string file;
        internal readonly List<Item> items;
        internal readonly Dictionary<string,Item> profiles=new Dictionary<string,Item>(StringComparer.OrdinalIgnoreCase);
        readonly Settings ui;
        internal Presets(Preferences prefs,Settings current=null)
        {
            ui=current??new Settings();
            json=prefs.json;
            file=Path.Combine(prefs.folder,"presets.json");
            items=File.Exists(file)?json.Deserialize<List<Item>>(Read(file,524288)):new List<Item>();
            if(items==null || items.Count>100)throw new InvalidDataException(ui.T("Check the presets file","Проверь файл пресетов"));
            foreach(var item in items)
            {
                Validate(item);
                if(item.apps==null)item.apps=new List<string>();
                foreach(string exe in item.apps)
                {
                    ui.CheckExe(exe);
                    profiles.Add(exe,item);
                }
            }
        }
        internal void Assign(string exe,string name)
        {
            ui.CheckExe(exe);
            var item=string.IsNullOrEmpty(name)?null:Find(name);
            Item old;
            if(profiles.TryGetValue(exe,out old))
            {
                old.apps.RemoveAll(app=>string.Equals(app,exe,StringComparison.OrdinalIgnoreCase));
                profiles.Remove(exe);
            }
            if(item!=null)
            {
                if(profiles.Count>=64)throw new InvalidOperationException(ui.T("You can assign up to 64 apps","Не больше 64 приложений"));
                profiles.Add(exe,item);
                item.apps.Add(exe);
            }
            Preferences.Write(file,json.Serialize(items));
        }
        // Only copy validated appearance fields. Shortcuts, capture and system policies stay global.
        internal static Settings ForApp(Settings current,string exe)
        {
            Item item;
            if(current.profiles==null || !current.profiles.TryGetValue(exe,out item))return current;
            var result=current.Copy();
            foreach(string key in Fields)typeof(Settings).GetField(key).SetValue(result,item.style[key]);
            return result;
        }
        string Read(string path,int limit)
        {
            if(new FileInfo(path).Length>limit)throw new InvalidDataException(ui.T("The preset file is too large","Файл пресета слишком большой"));
            return File.ReadAllText(path);
        }
        Item Create(string name,Settings value)
        {
            name=(name??"").Trim();
            if(name.Length==0 || name.Length>48 || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                throw new FormatException(ui.T("Enter a name of up to 48 characters without special symbols","Введи название до 48 знаков без специальных символов"));
            var style=new Dictionary<string,object>();
            foreach(var key in Fields)style[key]=typeof(Settings).GetField(key).GetValue(value);
            return new Item {name=name,style=style,format=Format};
        }
        void Validate(Item item)
        {
            // Drop retired options before validating older presets.
            if(item!=null && item.style!=null)
            {
                item.style.Remove("forbiddenOn");
                item.style.Remove("fastScrollOn");
                item.style.Remove("profile");
                item.style.Remove("textChoice");
                item.style.Remove("keyEffectsOn");
                item.style.Remove("escapeOn");
                if(!item.style.ContainsKey("followRipple"))item.style["followRipple"]=false;
                if(!item.style.ContainsKey("followDelay"))item.style["followDelay"]=ui.followDelay;
                if(!item.style.ContainsKey("shadowOn"))item.style["shadowOn"]=false;
                if(!item.style.ContainsKey("saveOn"))item.style["saveOn"]=ui.saveOn;
                if(!item.style.ContainsKey("weightOn"))item.style["weightOn"]=ui.weightOn;
                foreach(string id in new[]{"selectAllOn","findOn","ctrlDragOn","volumeOn","navigationOn","languageOn","capsOn"})
                    if(!item.style.ContainsKey(id))item.style[id]=typeof(Settings).GetField(id).GetValue(ui);
            }
            if(item==null || item.format!=Format || item.style==null || item.style.Count!=Fields.Length)
                throw new InvalidDataException(ui.T("Choose a compatible hypr Cursor preset","Нужен совместимый пресет hypr Cursor"));
            foreach(var field in Fields)
            {
                object v;
                if(!item.style.TryGetValue(field,out v) || !(v is bool || v is string || v is int || v is decimal || v is double))
                    throw new InvalidDataException(ui.T("The preset is damaged","Повреждён пресет"));
            }
            var value=json.ConvertToType<Settings>(item.style);
            value.language=ui.language;
            var clean=Create(item.name,value.Validate());
            item.style=clean.style;
            item.name=clean.name;
        }
        internal void Save(string name,Settings value) { Add(Create(name,value.Validate())); }
        internal void Import(string path)
        {
            var item=json.Deserialize<Item>(Read(path,16384));
            Validate(item);
            item.apps=new List<string>();
            Add(item);
        }
        void Add(Item item)
        {
            if(items.Count>=100)throw new InvalidOperationException(ui.T("You have 100 presets. Delete one before adding another.","Сохранено 100 пресетов. Удали ненужный перед добавлением."));
            var title=item.name;
            int n=2;
            while(items.Exists(p=>string.Equals(p.name,item.name,StringComparison.OrdinalIgnoreCase)))
                item.name=title.Substring(0,Math.Min(42,title.Length))+" ("+(n++)+")";
            items.Insert(0,item);
            Preferences.Write(file,json.Serialize(items));
        }
        internal void Remove(string name)
        {
            var item=Find(name);
            items.Remove(item);
            foreach(string exe in item.apps)profiles.Remove(exe);
            Preferences.Write(file,json.Serialize(items));
        }
        Item Find(string name)
        {
            var item=items.Find(p=>p.name==name);
            if(item==null)throw new InvalidDataException(ui.T("Preset not found","Пресет не найден"));
            return item;
        }
        internal string Export(string name)
        {
            var item=Find(name);
            return json.Serialize(new {item.format,item.name,item.style});
        }
    }
}
