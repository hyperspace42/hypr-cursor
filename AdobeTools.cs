using System;
using System.IO;
using System.Collections.Generic;

namespace Hypr
{
    internal static class AdobeTools
    {
        static readonly Dictionary<string,string> names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal static readonly Dictionary<string,string[]> tools=new Dictionary<string,string[]>();
        static AdobeTools()
        {
            using (var reader=new StreamReader(typeof(AdobeTools).Assembly.GetManifestResourceStream("tools")))
            {
                string line;
                while ((line=reader.ReadLine())!=null)
                {
                    if (line.Length==0) continue;
                    string[] row=line.Split('|');
                    string app=row[0].Substring(0,2);
                    tools.Add(row[0],row);
                    foreach (string name in row[3].Split(',')) names.Add(app+name,row[0]);
                }
            }
        }
        internal static string Kind(string app,string name)
        {
            string kind;
            return names.TryGetValue(app+name,out kind)?kind:null;
        }
        internal static bool Known(string kind) { return kind!=null && tools.ContainsKey(kind); }
    }
}
