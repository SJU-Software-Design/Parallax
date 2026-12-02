using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using ShadeLink.Beach;

namespace ShadeLink.Editor
{
    public static class BeachLabelLifetimeTests
    {
        [Serializable] sealed class Report
        {
            public bool passed;
            public string error;
            public List<string> checks=new List<string>();
        }
        static Report report;
        static void Require(bool condition,string description)
        {
            if(!condition)throw new InvalidOperationException(description);
            report.checks.Add(description);
        }
        static bool ContainsCallback(FieldInfo eventField,Action<Font> callback)
        {
            var handlers=eventField.GetValue(null) as Action<Font>;
            if(handlers==null)return false;
            foreach(var handler in handlers.GetInvocationList())if(handler.Equals(callback))return true;
            return false;
        }
        public static void Run()
        {
            if(!Application.isBatchMode||Application.isPlaying)
                throw new InvalidOperationException("Beach label lifetime checks require an isolated non-playing batch Editor.");
            string project=Path.GetFullPath(Path.Combine(Application.dataPath,"..")).Replace('\\','/');
            if(!project.StartsWith("D:/ParallaxWork/Builds/",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Run this fixture only in a generated project under D:/ParallaxWork/Builds.");
            string output=Path.GetFullPath("Validation/Beach/beach-label-lifetime-results.json");
            var args=Environment.GetCommandLineArgs();
            for(int i=0;i+1<args.Length;i++)if(args[i]=="-beach-label-lifetime-report")output=Path.GetFullPath(args[i+1]);
            report=new Report();
            GameObject fixture=null;
            Material material=null;
            Action<Font> callback=null;
            try
            {
                const BindingFlags instanceFlags=BindingFlags.Instance|BindingFlags.NonPublic;
                var start=typeof(BeachLabel).GetMethod("Start",instanceFlags);
                var update=typeof(BeachLabel).GetMethod("UpdateFont",instanceFlags);
                var materialField=typeof(BeachLabel).GetField("ownedMaterial",instanceFlags);
                var eventField=typeof(Font).GetField("textureRebuilt",BindingFlags.Static|BindingFlags.NonPublic);
                Require(start!=null&&update!=null&&materialField!=null&&eventField!=null,"Real label initialization, callback, owned material and font event are available");
                var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                Require(font!=null&&Shader.Find("ShadeLink/WorldText")!=null,"Built-in fixture font and production world-text shader exist");
                fixture=new GameObject("Inactive beach label lifetime regression");
                fixture.SetActive(false);
                var label=fixture.AddComponent<BeachLabel>();
                label.caption="Beach label lifetime regression";label.fontOverride=font;
                start.Invoke(label,null);
                material=materialField.GetValue(label) as Material;
                Require(!label.gameObject.activeInHierarchy&&material!=null,"Never-active label can be initialized by the existing reflection fixture path");
                var handlers=eventField.GetValue(null) as Action<Font>;
                if(handlers!=null)foreach(var handler in handlers.GetInvocationList())
                    if(ReferenceEquals(handler.Target,label)&&handler.Method==update)callback=(Action<Font>)handler;
                Require(callback!=null&&ContainsCallback(eventField,callback),"Captured callback is the actual subscribed production handler");
                UnityEngine.Object.DestroyImmediate(fixture);fixture=null;
                Require(label==null&&material!=null,"Destroying the never-active label leaves its owned material and retained callback for the regression");
                Require(ContainsCallback(eventField,callback),"Never-active destruction reproduces the stale font-event subscription");
                callback(font);
                Require(!ContainsCallback(eventField,callback),"Destroyed callback removes its font-event subscription without accessing the dead component");
                Require(material==null&&ReferenceEquals(materialField.GetValue(label),null),"Destroyed callback releases its material and clears the managed ownership field");
                callback(font);
                Require(!ContainsCallback(eventField,callback)&&ReferenceEquals(materialField.GetValue(label),null),"Repeated retained callback is safe and resource cleanup is idempotent");
                report.passed=true;
                Debug.Log("BEACH_LABEL_LIFETIME_TESTS_PASSED checks="+report.checks.Count);
            }
            catch(Exception error){report.error=error.ToString();throw;}
            finally
            {
                if(callback!=null)Font.textureRebuilt-=callback;
                if(fixture!=null)UnityEngine.Object.DestroyImmediate(fixture);
                if(material!=null)UnityEngine.Object.DestroyImmediate(material);
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                File.WriteAllText(output,JsonUtility.ToJson(report,true));
            }
        }
    }
}
