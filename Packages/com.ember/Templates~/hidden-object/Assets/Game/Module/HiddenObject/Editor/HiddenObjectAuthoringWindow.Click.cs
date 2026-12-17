using System;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        [SerializeField] private HiddenObjectAssistSettings _clickEdit;
        [SerializeField] private string _editingItem, _editingSeal, _editingDependency;
        [SerializeField] private Sprite _editingSprite;
        [SerializeField] private int _seedMode;
        [SerializeField] private bool _clickPanel, _interactionPreview;
        private Texture2D _overlay;
        private RectInt _grid;
        private string _clickReport;
        private bool _showOverlay=true;
        private (int width,int height,Rect safe) _clickWindow;

        private void CheckClickWindow()
        {
            if(_draftLevel==null||_draftLevel.LayoutMode!=HiddenObjectLayoutMode.AdaptiveLegacy) return;
            var current=(Screen.width,Screen.height,Screen.safeArea);
            if(_clickWindow.Equals(current)) return;
            _clickWindow=current;
            ReleaseClickPreview();
            if(_generationJob==null&&_plan==null) return;
            CancelGeneration();
            _preview?.Dispose();
            _preview=null;
            _plan=null;
            _diagnostic="窗口或安全区变化，请重新生成";
        }

        private void ReleaseClickPreview()
        {
            if(_overlay) DestroyImmediate(_overlay);
            _overlay=null;
            _clickReport=null;
        }

        private void ClickLimitsEditor()
        {
            EditorGUILayout.LabelField("点击下限 · 短边 / 有效内核  [1, 16384]",EditorStyles.boldLabel);
            using var so=new SerializedObject(_draftLevel);
            var property=so.FindProperty("_clickLimits");
            var c=(HiddenObjectClickLimits)property.boxedValue;
            if(c.Equals(default(HiddenObjectClickLimits))) c=HiddenObjectClickLimits.Defaults;
            EditorGUI.BeginChangeCheck();
            Vector2 fixedPair=EditorGUILayout.Vector2Field("固定逻辑 dp360",new Vector2(c.fixedLogicalShort,c.fixedLogicalCore));
            Vector2 logical=EditorGUILayout.Vector2Field("自适应逻辑 dp360",new Vector2(c.adaptiveLogicalShort,c.adaptiveLogicalCore));
            Vector2 actual=EditorGUILayout.Vector2Field("自适应实际 px",new Vector2(c.adaptiveActualShort,c.adaptiveActualCore));
            bool changed=EditorGUI.EndChangeCheck();
            bool reset=GUILayout.Button("恢复默认点击下限");
            if(changed||reset)
            {
                c.schema=1;
                (c.fixedLogicalShort,c.fixedLogicalCore)=(fixedPair.x,fixedPair.y);
                (c.adaptiveLogicalShort,c.adaptiveLogicalCore)=(logical.x,logical.y);
                (c.adaptiveActualShort,c.adaptiveActualCore)=(actual.x,actual.y);
                property.boxedValue=reset?default(HiddenObjectClickLimits):c;
                if(so.ApplyModifiedProperties()) Dirty();
            }
            try { _=_draftLevel.ClickLimits; }
            catch(Exception ex) { EditorGUILayout.HelpBox(ex.Message,MessageType.Error); }
        }

        private static string ClickDependency(Sprite sprite) => sprite
            ? AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(sprite)).ToString() : "";

        private void ReadClickInput(HiddenObjectItem item)
        {
            _editingItem=item.Id;
            _editingSeal=item.AssistSeal;
            _editingSprite=item.Sprite;
            _editingDependency=ClickDependency(item.Sprite);
            _clickEdit=item.AssistSettings;
        }

        internal void SyncClickInput(HiddenObjectItem item)
        {
            // 输入 Undo 只还原窗口，已应用配置的 Undo 会改变目录中的认证签名。
            if(_editingItem==item.Id&&_editingSeal==item.AssistSeal) return;
            ReleaseClickPreview();
            ReadClickInput(item);
        }

        private bool ClickSourceChanged(HiddenObjectItem item) => _editingItem==item.Id&&
            (_editingSprite!=item.Sprite||_editingDependency!=ClickDependency(item.Sprite));

        private void EditClick(int index)
        {
            _clickPanel=EditorGUILayout.Foldout(_clickPanel,"点击辅助 · 单件",true);
            if(!_clickPanel) return;
            var item=_draftCatalog.Items[index];
            SyncClickInput(item);
            if(ClickSourceChanged(item))
                EditorGUILayout.HelpBox("图片或导入内容已变化。请清除辅助并确认新图坐标后重新编辑。",MessageType.Warning);
            EditorGUILayout.HelpBox("左下为原点。轴角 0° 向右，90° 向上。宽度和半径用原生格。点选或修改后请应用，再保存草稿。切换物品会丢弃未应用的输入。",MessageType.Info);
            using(var so=new SerializedObject(this))
            {
                var p=so.FindProperty("_clickEdit");
                void Field(string name,string title)=>EditorGUILayout.PropertyField(p.FindPropertyRelative(name),new GUIContent(title),true);
                Field("angle","主轴角度 [0,180)");
                Field("width","单侧扩展");
                Field("fill","填充孔种子");
                Field("protect","保护孔种子");
                Field("capsules","局部胶囊");
                if(so.ApplyModifiedProperties()) ReleaseClickPreview();
            }
            if(GUILayout.Button("应用并重建预览")) ApplyClick(index,_clickEdit);
            if(GUILayout.Button("清除辅助，恢复原始点击")) ApplyClick(index,default);
            if(GUILayout.Button("读取草稿并诊断")) ApplyClick(index,item.AssistSettings);
            if(!string.IsNullOrEmpty(_clickReport)) EditorGUILayout.HelpBox(_clickReport,MessageType.None);
            if(!_overlay||!item.Sprite) return;
            _showOverlay=EditorGUILayout.ToggleLeft("叠层：蓝可见，绿辅助，紫保护，红裁切",_showOverlay);
            _seedMode=GUILayout.Toolbar(_seedMode,new[]{"观察","填孔","保护"});
            var box=GUILayoutUtility.GetRect(210,210);
            float scale=Mathf.Min(box.width/_grid.width,box.height/_grid.height);
            var canvas=new Rect(Vector2.zero,new Vector2(_grid.width,_grid.height)*scale){center=box.center};
            var hit=item.HitShape;
            var image=new Rect(Vector2.zero,new Vector2(hit.Width,hit.Height)*scale){center=box.center};
            _previewSprites??=new HiddenObjectPreviewSprites();
            GUI.DrawTexture(image,_previewSprites.Get(item.Sprite));
            if(_showOverlay)
            {
                GUI.DrawTexture(canvas,_overlay);
                void Core(Vector2 center,float side,Color color)
                {
                    var p=center-hit.Origin;
                    var size=new Vector2(side/hit.Step.x,side/hit.Step.y)*scale;
                    var rect=new Rect(Vector2.zero,size){center=new Vector2(image.x+p.x/hit.Step.x*scale,image.yMax-p.y/hit.Step.y*scale)};
                    if(Event.current.type==EventType.Repaint) Handles.DrawSolidRectangleWithOutline(rect,Color.clear,color);
                }
                Core(hit.Core,hit.CoreSide,Color.yellow);
                Core(item.EffectiveCore,item.EffectiveCoreSide,Color.white);
            }
            EditorGUILayout.LabelField("黄框原核，白框有效核（重合时白色）",EditorStyles.miniLabel);
            var ev=Event.current;
            if(_seedMode!=0&&ev.type==EventType.MouseDown&&ev.button==0&&image.Contains(ev.mousePosition))
            {

                var point=new Vector2Int(Mathf.FloorToInt((ev.mousePosition.x-image.x)/scale),
                    hit.Height-1-Mathf.FloorToInt((ev.mousePosition.y-image.y)/scale));
                AddClickSeed(point,_seedMode==1);
                ev.Use();
                Repaint();
            }
        }

        internal void AddClickSeed(Vector2Int point,bool fill)
        {
            Undo.RecordObject(this,"点选寻物孔洞");
            if(fill) Append(ref _clickEdit.fill,point);
            else Append(ref _clickEdit.protect,point);
        }

        private static void Append(ref Vector2Int[] values,Vector2Int point)
        {
            Array.Resize(ref values,(values?.Length??0)+1);
            values[^1]=point;
        }

        internal void ApplyClick(int index,HiddenObjectAssistSettings settings)
        {
            ReleaseClickPreview();
            var item=_draftCatalog.Items[index];
            if(!settings.Empty&&ClickSourceChanged(item))
            {
                _clickReport=item.Id+"/sprite AssistSourceChanged 请清除辅助，确认新图坐标后重新配置";
                return;
            }
            var result=HiddenObjectClickAuthoring.TryBuildDraft(item,settings);
            if(!result.Success)
            {
                _clickReport=$"{item.Id}/{result.Field} {result.Diagnostic}";
                return;
            }
            if(result.Changed)
            {
                Undo.RecordObject(_draftCatalog,"重建寻物点击辅助");
                HiddenObjectClickAuthoring.CommitDraft(item,result);
                EditorUtility.SetDirty(_draftCatalog);
                Dirty();
            }
            ReadClickInput(item);
            try
            {
                var cells=HiddenObjectClickAuthoring.GetPreview(item,out _grid);
                var palette=new[]{Color.clear,new Color(0,.5f,1,.4f),new Color(0,1,.3f,.75f),Color.magenta,Color.red};
                var colors=new Color32[cells.Count];
                for(int i=0;i<colors.Length;i++) colors[i]=palette[(int)cells[i]];
                _overlay=new Texture2D(_grid.width,_grid.height,TextureFormat.RGBA32,false)
                    {hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Point};
                _overlay.SetPixels32(colors);
                _overlay.Apply(false,true);
                _clickReport=result.Diagnostic+"\n"+HiddenObjectClickAuthoring.Analyze(item,_draftLevel);
            }
            catch(Exception ex) { _clickReport=item.Id+" "+ex.Message; }
        }
    }
}
