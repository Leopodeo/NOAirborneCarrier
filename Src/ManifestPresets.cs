using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;
using Entry=AirborneCarrier.PresetLibrary.Entry;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    internal static partial class ManifestPanel
    {
        enum Scope { Wing,Kit,Carrier }
        sealed class Library
        {
            internal readonly PresetLibrary file=new PresetLibrary();
            internal Scope scope;
            internal AircraftDefinition type;
            internal string key,status;
            internal int page;
            internal bool include,error;
            internal Entry pending,replacement;
            internal TMP_InputField input;
            internal void Note(string message,bool warning=true){status=message;error=warning;}
            internal void Clear(){pending=replacement=null;status=null;}
        }
        static Library library;
        internal static bool Naming=>library!=null&&library.input&&library.input.isFocused;

        static void OpenLibrary(Scope scope)
        {
            var type=scope==Scope.Carrier?Plugin.Type:scope==Scope.Kit?Definition:null;
            var page=library=new Library{scope=scope,type=type,key=type?type.jsonKey:"",
                include=scope==Scope.Wing&&carrierFit!=null&&carrierFit.fuel>=Presets.MinFuel};
            page.Note(page.file.Open());
            if(page.file.Ready)page.input=NameField();
        }
        static void CloseLibrary()
        {
            if(library!=null&&library.input)
            {
                library.input.gameObject.SetActive(false);
                U.Destroy(library.input.gameObject);
            }
            library=null;
        }
        static TMP_InputField NameField()
        {
            var root=Rect(sheet,"Preset name");
            root.gameObject.SetActive(false);
            root.sizeDelta=new Vector2(525,42);root.anchoredPosition=new Vector2(21,-90);
            var fill=root.gameObject.AddComponent<Image>();fill.color=emptyCell;
            var view=Rect(root,"Viewport");Stretch(view);
            view.offsetMin=new Vector2(12,1);view.offsetMax=new Vector2(-12,-1);
            view.gameObject.AddComponent<RectMask2D>();
            TextMeshProUGUI Line(string name,Color color)
            {
                var r=Rect(view,name);Stretch(r);
                var t=r.gameObject.AddComponent<TextMeshProUGUI>();
                t.font=font;t.fontSize=18;t.color=color;t.alignment=TextAlignmentOptions.MidlineLeft;
                t.textWrappingMode=TextWrappingModes.NoWrap;t.richText=false;t.raycastTarget=false;
                return t;
            }
            // Configure the field before OnEnable so TMP creates its caret
            // against the same font and clipped viewport as the visible text.
            var field=root.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic=fill;field.textViewport=view;
            field.textComponent=Line("Name",text);
            var hint=Line("Hint",faint);hint.text="Name this preset";
            field.placeholder=hint;field.characterLimit=PresetLibrary.NameLimit;
            field.lineType=TMP_InputField.LineType.SingleLine;field.richText=false;
            field.navigation=new Navigation{mode=Navigation.Mode.None};
            return field;
        }

        static void SavePreset()
        {
            var page=library;
            string name=page.input.text.Trim();
            if(name.Length==0){page.Note("Give the preset a name first.");page.input.ActivateInputField();return;}
            var row=new Entry{name=name};
            if(page.scope==Scope.Wing)
            {
                var error=row.Capture(wing,faction);
                if(error!=null){page.Note(error);return;}
                if(page.include)row.equipment=carrierFit.Clone();
            }
            else if(page.scope==Scope.Carrier)row.equipment=carrierFit.Clone();
            else
            {
                var kit=new Sortie(page.type,faction,Focus.kit,Focus.custom);
                if(kit.error!=null){page.Note(kit.error);return;}
                row.equipment=kit.spec.Clone();
            }
            if(row.equipment!=null)
            {
                if(row.equipment.fuel<Presets.MinFuel)
                {
                    page.Note("Set at least "+Presets.MinFuel+"% carrier fuel or save the bays alone.");
                    return;
                }
                var why=new Sortie(page.type?page.type:Plugin.Type,faction,Presets.Custom,row.equipment).error;
                if(why!=null){page.Note(why);return;}
            }
            var prior=page.file.For(page.key).FirstOrDefault(p=>string.Equals(name,p.name,StringComparison.OrdinalIgnoreCase));
            if(prior==null)WritePreset(null,row);
            else{page.Clear();page.pending=prior;page.replacement=row;}
        }
        static void WritePreset(Entry old,Entry replacement)
        {
            var page=library;
            string error=page.file.Change(old,replacement);
            page.Clear();
            if(error!=null){page.Note(error);return;}
            if(replacement!=null)
            {
                page.input.text="";page.page=0;
                page.Note("Saved locally    /    "+replacement.name,false);
            }
            else page.Note("Deleted    /    "+old.name,false);
        }
        static void LoadPreset(Entry row)
        {
            var page=library;
            WingPlan draft=null;
            if(page.scope==Scope.Wing)
            {
                string why=row.Resolve(faction,out draft);
                if(why!=null){page.Note(why);return;}
            }
            var kit=page.scope==Scope.Wing&&!page.include?null:row.equipment;
            if(kit!=null)
            {
                var fit=new Sortie(page.type?page.type:Plugin.Type,faction,Presets.Custom,kit);
                if(fit.error!=null)
                {
                    page.Note(fit.error+(draft!=null?". Switch AC-91 off to load only the bays.":""));
                    return;
                }
            }
            // Replace the draft only after every aircraft and both bays pass.
            if(draft!=null)
            {
                wing=draft;
                Select(wing.port.Length==0&&wing.starboard.Length>0?1:0,0);
            }
            if(page.scope==Scope.Kit)Customize(kit.Clone());
            else if(kit!=null){carrierFit=kit.Clone();changedFit=true;}
            string what=draft==null?"":kit==null?"   /   Both bays":"   /   Both bays and AC-91";
            notice="Loaded "+row.name+what+". Press Apply to keep changes.";
            CloseLibrary();
        }
        static string Detail(Entry item)
        {
            var fit=item.equipment;
            if(item.wing==null)return fit.fuel+"% fuel     "+fit.mounts.Count(k=>k!="")+" / "+fit.mounts.Length+" stations";
            var plan=Manifest.Decode(item.wing);
            if(plan==null)return "Check aircraft and stores";
            string count(BerthSpec[] row)=>row.Count(s=>!s.empty)+"/"+row.Length;
            return "Port "+count(plan.port)+"    Stbd "+count(plan.starboard)+(fit==null?"":"    AC-91 "+fit.fuel+"%");
        }

        static void LibraryPage()
        {
            const int per=8,end=576;
            var page=library;
            bool whole=page.scope==Scope.Wing;
            var rows=page.file.For(page.key).ToArray();
            page.page=Clamp(page.page,0,Max(0,(rows.Length-1)/per));
            int offset=page.page*per,count=Min(per,rows.Length-offset);
            sheet.sizeDelta=new Vector2(W,end+75);
            sheet.localScale=Vector3.one;
            Node(0,0,W,3,null,text,lit);
            Label(19,12,1059,35,"MY PRESETS    /    "+(whole?"BOTH BAYS":page.type.unitName),hot,22);
            Label(20,46,1059,35,whole?
                "Save each berth, fuel load and station. The AC-91 switch controls both saving and loading carrier equipment.":
                "Save fuel and station choices for this aircraft. Loading a preset changes the draft until you press Apply.",faint,16);
            var before=page.pending;
            if(page.input)page.input.gameObject.SetActive(before==null);
            if(before!=null)
            {
                var after=page.replacement;
                Label(21,90,680,42,(after==null?"Delete ":"Replace ")+before.name+"?",gold,19);
                Key(703,90,182,42,after==null?"DELETE":"REPLACE","preset-confirm",()=>WritePreset(before,after),Panel.reject);
                Key(892,90,187,42,"CANCEL","preset-keep",page.Clear);
            }
            else if(page.file.Ready)
            {
                Key(552,90,189,42,"SAVE CURRENT","preset-save",SavePreset,lit);
                if(whole&&carrierFit!=null)
                    Key(748,90,331,42,page.include?"INCLUDE AC-91    ON":"INCLUDE AC-91    OFF","preset-include",
                        ()=>{page.include=!page.include;page.Clear();},page.include?lit:dim);
                else Label(748,90,331,42,whole?"Bays only":"Fuel and stores",faint,16,true);
            }
            string status=page.status??(rows.Length==0?"No saved presets yet.":rows.Length+" saved locally");
            Label(20,140,1059,35,status,page.status==null?faint:page.error?gold:hot,17);
            Rule(180);
            for(int i=0;i<count;i++)
            {
                int index=i+offset,y=191+i*47;
                var row=rows[index];
                Node(21,y,1058,41,null,text,row==before?dim:alt);
                Label(28,y,437,41,row.name,text,18);
                Label(470,y,338,41,Detail(row),faint,16);
                Key(812,y,126,41,"LOAD","preset-load-"+index,before==null?(Action)(()=>LoadPreset(row)):null,lit);
                Key(944,y,135,41,"DELETE","preset-delete-"+index,before==null?(Action)(()=>{
                    page.Clear();page.pending=row;
                }):null);
            }
            Rule(end);
            if(rows.Length>per)
            {
                Key(21,end+14,152,42,"PREVIOUS","page-prev",offset>0&&before==null?(Action)(()=>page.page--):null);
                Key(179,end+14,152,42,"NEXT","page-next",offset+count<rows.Length&&before==null?(Action)(()=>page.page++):null);
                Label(346,end+14,320,42,(offset+1)+" - "+(offset+count)+"  /  "+rows.Length,faint);
            }
            Key(908,end+14,171,42,"BACK","back",()=>{if(before==null)CloseLibrary();else page.Clear();});
        }
    }
}
