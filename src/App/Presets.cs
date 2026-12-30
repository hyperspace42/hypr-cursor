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
        const string Effects="liveHalo ripple followRipple releaseOn pickOn penOn browserOpenOn browserCloseOn "+
            "browserSwitchOn browserLoadOn browserVideoOn browserZoomOn historyOn saveOn weightOn sliderOn longPressOn "+
            "busyOn workingOn sleepOn wakeOn idleOn findOn ctrlDragOn volumeOn navigationOn languageOn capsOn "+
            "shortcutsOn mediaOn systemZoomOn linkDragOn";
        internal static readonly string[] EffectIds=Effects.Split(' ');
        static readonly string[] Fields=("size trailSize hoverSize gap edge diskSize backing duration spring stretch followDelay scrollSize "+
            "typingChoice typingThreshold typingStartDelay typingDelay sleepDelay color accent diskColor outline "+
            "feel dotDeform otherDeform adaptiveOn context diskOn shadowOn "+Effects).Split(' ');
        readonly JavaScriptSerializer json;
        readonly string file,effectsFile;
        internal readonly List<Item> items;
        internal readonly Dictionary<string,Item> profiles=new Dictionary<string,Item>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string,string[]> muted=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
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
            // Local overrides survive a change of preset and never travel with an export.
            effectsFile=Path.Combine(prefs.folder,"app-effects.json");
            if(File.Exists(effectsFile))
            {
                var saved=json.Deserialize<Dictionary<string,string[]>>(Read(effectsFile,131072));
                if(saved==null || saved.Count>64)throw new InvalidDataException(ui.T("Check the app profiles","Проверь профили приложений"));
                foreach(var entry in saved)
                {
                    ui.CheckExe(entry.Key);
                    var disabled=entry.Value==null?null:Array.FindAll(entry.Value,id=>id!="selectAllOn" && id!="cutOn" && id!="sparks");
                    ValidateEffects(disabled);
                    if(disabled.Length!=0 || !profiles.ContainsKey(entry.Key))muted.Add(entry.Key,disabled);
                }
            }
        }
        private void ValidateEffects(string[] ids)
        {
            if(ids==null || ids.Length>EffectIds.Length || Array.Exists(ids,id=>Array.IndexOf(EffectIds,id)<0) ||
                new HashSet<string>(ids).Count!=ids.Length)
                throw new InvalidDataException(ui.T("Check the effects in this profile","Проверь эффекты в профиле"));
        }
        internal void Assign(string exe,string name,string[] disabled=null)
        {
            ui.CheckExe(exe);
            var item=string.IsNullOrEmpty(name)?null:Find(name);
            if(disabled!=null)ValidateEffects(disabled);
            if(name!=null && !profiles.ContainsKey(exe) && !muted.ContainsKey(exe))
            {
                var apps=new HashSet<string>(profiles.Keys,StringComparer.OrdinalIgnoreCase);
                apps.UnionWith(muted.Keys);
                if(apps.Count>=64)throw new InvalidOperationException(ui.T("You can assign up to 64 apps","Не больше 64 приложений"));
            }
            Item old;
            profiles.TryGetValue(exe,out old);
            if(item!=old)
            {
                if(old!=null)old.apps.RemoveAll(app=>string.Equals(app,exe,StringComparison.OrdinalIgnoreCase));
                profiles.Remove(exe);
                if(item!=null)
                {
                    profiles.Add(exe,item);
                    item.apps.Add(exe);
                }
                Preferences.Write(file,json.Serialize(items));
            }
            // Empty style follows global settings, null unassigns the app entirely.
            if(disabled==null)muted.TryGetValue(exe,out disabled);
            if(name!=null && (item==null || disabled!=null && disabled.Length>0))
                muted[exe]=disabled??new string[0];
            else if(!muted.Remove(exe))return;
            Preferences.Write(effectsFile,json.Serialize(muted));
        }
        // Only copy validated appearance fields. Shortcuts, capture and system policies stay global.
        internal static Settings ForApp(Settings current,string exe)
        {
            Item item=null;
            string[] disabled=null;
            if(current.profiles!=null)current.profiles.TryGetValue(exe,out item);
            if(current.muted!=null)current.muted.TryGetValue(exe,out disabled);
            if(item==null && (disabled==null || disabled.Length==0))return current;
            var result=current.Copy();
            if(item!=null)foreach(string key in Fields)typeof(Settings).GetField(key).SetValue(result,item.style[key]);
            if(disabled!=null)foreach(string key in disabled)typeof(Settings).GetField(key).SetValue(result,false);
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
                item.style.Remove("selectAllOn");
                item.style.Remove("cutOn");
                item.style.Remove("escapeOn");
                item.style.Remove("sparks");
                if(!item.style.ContainsKey("followRipple"))item.style["followRipple"]=false;
                if(!item.style.ContainsKey("followDelay"))item.style["followDelay"]=ui.followDelay;
                if(!item.style.ContainsKey("shadowOn"))item.style["shadowOn"]=false;
                if(!item.style.ContainsKey("liveHalo"))item.style["liveHalo"]=false;
                if(!item.style.ContainsKey("saveOn"))item.style["saveOn"]=ui.saveOn;
                if(!item.style.ContainsKey("weightOn"))item.style["weightOn"]=ui.weightOn;
                foreach(string id in new[]{"findOn","ctrlDragOn","volumeOn","navigationOn","languageOn","capsOn",
                    "shortcutsOn","mediaOn","systemZoomOn","linkDragOn"})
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
