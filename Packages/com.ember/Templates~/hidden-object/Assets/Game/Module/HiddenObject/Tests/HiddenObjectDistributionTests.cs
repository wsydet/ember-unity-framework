using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectDistributionTests
    {
        #region 内部参数
        private static readonly string EVIDENCE=System.IO.Path.Combine(TestContext.CurrentContext.WorkDirectory ?? "Temp","HiddenObjectTests","HiddenObjectDistributionTests")+System.IO.Path.DirectorySeparatorChar;
        private readonly List<UnityEngine.Object> _owned=new();
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private HiddenObjectLevel Fixture(HiddenObjectDifficulty difficulty=HiddenObjectDifficulty.Easy,float width=60)
        {
            var source=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");
            var level=UnityEngine.Object.Instantiate(source);_owned.Add(level);level.ConfigureDifficulty(difficulty);
            using var so=new SerializedObject(level);so.FindProperty("_region").rectValue=new Rect(-width/2,-2.75f,width,5.5f);so.ApplyModifiedPropertiesWithoutUndo();return level;
        }
        private HiddenObjectLevel FixedLayoutFixture()
        {
            var level = Fixture();
            var catalog = UnityEngine.Object.Instantiate(level.Catalog);
            _owned.Add(catalog);
            using var data = new SerializedObject(level);
            data.FindProperty("_catalog").objectReferenceValue = catalog;
            data.ApplyModifiedPropertiesWithoutUndo();

            // The adaptive sample's authored sizes exceed the fixed viewport's 2px error budget.
            // Use the same certified geometry at fixed scale. Allow a 20px square at any rotation
            // plus half a pixel of margin, and keep narrow sprites above the 32px short-edge limit.
            float core = 20.5f * Mathf.Sqrt(2f) / level.Viewport.LogicalPixelsPerWorld;
            foreach (var item in catalog.Items)
            {
                float size = Mathf.Max(1.2f, core / item.HitShape.CoreSide);
                item.ConfigureAppearance(size, item.SizeClass, Vector2.one, item.Rotation,
                    item.SimilarityGroups.ToArray(), item.Weight);
            }
            return level;
        }

        private void Save(string name,IEnumerable<string> lines){Directory.CreateDirectory(Path.GetDirectoryName(EVIDENCE+name));File.WriteAllLines(EVIDENCE+name,lines);}
        private static string F(double n)=>n.ToString("R",CultureInfo.InvariantCulture);
        private static string Row(string fixture,int seed,HiddenObjectPlan p)=>string.Join(",",fixture,seed,HiddenObjectPlan.ALGORITHM_VERSION,p.ContentHash,p.PlanHash,p.Spawns.Count,F(p.GenerationMilliseconds),p.Attempts,p.Report.EdgePairs,F(p.Density),F(p.MinimumLogicalPixels),F(p.MinimumCorePixels),p.Report.BspNodes,p.Report.Leaves.Count,p.Report.CrossLeafCount,F(p.Report.LocalCoverageCV),F(p.Report.LeafCoverageCV),F(p.Report.NonEmptyBandCoverageCV),F(p.SupplyMilliseconds),F(p.LayoutMilliseconds),F(p.Report.FinalValidationMilliseconds));
        private const string HEADER="fixture,seed,algorithm,configHash,planHash,n,ms,attempts,edgePairs,coverage,minShortPx,minCorePx,bspNodes,leaves,crossLeaf,localCV,leafCV,nonEmptyBandCV,supplyMs,layoutMs,finalMs";
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        [TearDown] public void Cleanup(){foreach(var obj in _owned)if(obj!=null)UnityEngine.Object.DestroyImmediate(obj);_owned.Clear();}
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test] public void ClickLimits_GenerationRejectsBothProfiles()
        {
            var adaptive=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            _owned.Add(adaptive);
            foreach(var level in new[]{FixedLayoutFixture(),adaptive})
            {
                var limits=HiddenObjectClickLimits.Defaults;
                limits.fixedLogicalShort=limits.adaptiveActualShort=16384;
                level.ConfigureClickLimits(limits);
                var error=Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectPlan.Generate(level,1001));
                Assert.AreEqual("RotationClickSizeConflict",error.Code,error.Message);
                StringAssert.Contains(level==adaptive?"池预检":"instance=0",error.Message);
            }
        }

        [Test] public void Difficulty_ResolveAndOverrides_KeepUnselectedFieldsAndLegacyBytes()
        {
            var level=Fixture();string before=JsonUtility.ToJson(level);var easy=HiddenObjectEffectiveSettings.Resolve(level);Assert.AreEqual(60,easy.Total);
            level.Overrides.Set(HiddenObjectSetting.MisclickPenalty,true,2);level.ConfigureDifficulty(HiddenObjectDifficulty.Hard);var hard=HiddenObjectEffectiveSettings.Resolve(level);Assert.AreEqual(160,hard.Total);Assert.AreEqual(2,hard[HiddenObjectSetting.MisclickPenalty]);Assert.AreEqual("关卡覆盖",hard.Source(HiddenObjectSetting.MisclickPenalty));
            level.Overrides.Set(HiddenObjectSetting.MisclickPenalty,false,2);Assert.AreEqual(8,HiddenObjectEffectiveSettings.Resolve(level)[HiddenObjectSetting.MisclickPenalty]);
            using(var so=new SerializedObject(level)){so.FindProperty("_schema").intValue=0;so.ApplyModifiedPropertiesWithoutUndo();}string legacy=JsonUtility.ToJson(level);Assert.IsTrue(HiddenObjectEffectiveSettings.Resolve(level).Legacy);Assert.AreEqual(legacy,JsonUtility.ToJson(level));Assert.AreNotEqual(before,legacy);
            level.ConfigureDifficulty(HiddenObjectDifficulty.Easy);level.Overrides.Set(HiddenObjectSetting.Total,true,513);string invalid=JsonUtility.ToJson(level);
            Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectEffectiveSettings.Resolve(level));Assert.AreEqual(513,HiddenObjectEffectiveSettings.ResolveForEditing(level)[HiddenObjectSetting.Total]);Assert.AreEqual(invalid,JsonUtility.ToJson(level),"Raw editing inspection is read-only and cannot waive runtime validation");
            level.Overrides.Set(HiddenObjectSetting.Total,false,513);Assert.AreEqual(60,HiddenObjectEffectiveSettings.Resolve(level).Total);
        }
        [Test] public void PlanV4_ReproducesSnapshotAndStreams_AndRetryCreatesCompleteInitialSession()
        {
            var level=FixedLayoutFixture();var global=JsonUtility.ToJson(UnityEngine.Random.state);var a=HiddenObjectPlan.Generate(level,1010);var b=HiddenObjectPlan.Generate(level,1010);Assert.AreEqual(a.PlanHash,b.PlanHash);Assert.AreEqual(global,JsonUtility.ToJson(UnityEngine.Random.state));
            using var job = new HiddenObjectGenerationJob(level, 1010);
            // Compare synchronous generation with mixed slices. One trace row per atom
            // throughout global placement would exhaust the bounded 8192-row trace.
            int steps = 0;
            bool done;
            do
            {
                bool single = job.Slices.Count < 64;
                done = single ? job.Step(1, .01) : job.Step(128, 4);
                var slice = job.Slices[job.Slices.Count - 1];
                if (single && !done) Assert.AreEqual(1, slice.atoms);
                steps += slice.atoms;
                Assert.Less(steps, 300001);
            } while (!done);
            Assert.AreEqual(a.PlanHash, job.Result.PlanHash);
            using var failed=new HiddenObjectSession(a,1);failed.TryAddTime(1);failed.TryClear(1);failed.Tick(10000);Assert.AreEqual(HiddenObjectOutcome.Lost,failed.Outcome);
            level.Overrides.Set(HiddenObjectSetting.InitialSeconds,true,1);using var retry=new HiddenObjectSession(a,2,prepared:true);Assert.AreSame(a,retry.Plan);Assert.AreEqual(a.InitialSeconds,retry.RemainingSeconds);Assert.AreEqual(0,retry.ActiveElapsedSeconds);Assert.AreEqual(a.Hints,retry.Hints);Assert.AreEqual(a.TimeProps,retry.TimeProps);Assert.AreEqual(a.Clears,retry.Clears);Assert.AreEqual(0,retry.Misclicks);for(int i=0;i<a.Spawns.Count;i++)Assert.IsTrue(retry.IsAlive(i));
            Assert.AreNotEqual(HiddenObjectSeedSource.FromEntropy(7),HiddenObjectSeedSource.FromEntropy(7));
        }
        [Test] public void OverlappingTaskBands_AcceptsExistingDistinctBandsInsteadOfRequiringPreferredBandIds()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c02-l01.asset"));_owned.Add(level);
            var plan=HiddenObjectPlan.Generate(level,1010);int task=Enumerable.Range(0,plan.Tasks.Count).Single(i=>plan.Tasks[i].Id=="group-or");
            Assert.GreaterOrEqual(plan.Report.TargetBands[task],Math.Min(plan.Tasks[task].Supply,(int)plan.Settings[HiddenObjectSetting.TargetBands]));
            Assert.IsTrue(plan.Tasks.All(t=>t.Supply>=t.Guarantee));Assert.AreEqual(160,plan.Spawns.Count);Assert.AreEqual(95,plan.Region.width);
        }
        [Test] public void ConcaveAndRotated_GlobalDistance_PreservesExternalNotchesAndContainment()
        {
            Vector2[] u={new(-2,-2),new(2,-2),new(2,2),new(1,2),new(1,-1),new(-1,-1),new(-1,2),new(-2,2)};
            Vector2[] tile={new(-.5f,0),new(.5f,0),new(.5f,1),new(-.5f,1)};long pairs=0;
            Assert.AreEqual(.5f,HiddenObjectGeometry.Distance(new[]{u},new[]{tile},ref pairs),.0001f,"AABBs overlap, external notch remains usable");
            Assert.AreEqual(0,HiddenObjectGeometry.Distance(new[]{u},new[]{new[]{new Vector2(-1.9f,-1.9f),new Vector2(-1.1f,-1.9f),new Vector2(-1.1f,-1.1f),new Vector2(-1.9f,-1.1f)}},ref pairs));
            var first=new List<Vector2>();var second=new List<Vector2>();
            Assert.AreEqual(5,HiddenObjectGeometry.ClippedArea(new[]{u},new Rect(-2,-2,2,4),first,second),.0001f);
            Assert.AreEqual(0,HiddenObjectGeometry.ClippedArea(new[]{u},new Rect(-.5f,0,1,1),first,second),.0001f,"Empty external notch must not contribute to the actual density heatmap");
        }
        [Test] public void CertifiedOutline_CoversImportedAlpha_AndTransparentHolesRemainUnclickable()
        {
            CheckCertifiedOutline(Fixture().Catalog);
        }
        [Test] public void RebakedDraft_CoversImportedAlpha_AndTransparentHolesRemainUnclickable()
        {
            var level = AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");
            var copy = UnityEngine.Object.Instantiate(level.Catalog);
            _owned.Add(copy);
            foreach (var item in copy.Items) HiddenObjectOutlineBaker.Bake(item, level.Viewport.LogicalPixelsPerWorld);
            CheckCertifiedOutline(copy);
        }
        private void CheckCertifiedOutline(HiddenObjectCatalog catalog)
        {
            var rows=new List<string>{"item,vertices,paths,bakeErrorPx,coreSide,byteCount,conservativeExtraArea"};
            foreach(var item in catalog.Items)
            {
                Assert.IsTrue(item.GeometryCertified,item.Id);Assert.AreEqual(HiddenObjectOutlineBaker.Signature(item.Sprite),item.ResourceSignature);Assert.LessOrEqual(item.BakeError,2,item.Id);
                var rt=new HiddenObjectPreviewSprites();try
                {
                    var rendered=rt.Get(item.Sprite);var read=new Texture2D(rendered.width,rendered.height,TextureFormat.RGBA32,false,true);_owned.Add(read);var old=RenderTexture.active;
                    try{RenderTexture.active=rendered;read.ReadPixels(new Rect(0,0,read.width,read.height),0,0);read.Apply();}finally{RenderTexture.active=old;}
                    var pixels=read.GetPixels32();var bounds=item.Sprite.bounds;
                    for(int y=0;y<read.height;y++)for(int x=0;x<read.width;x++)if(pixels[y*read.width+x].a>0)
                    {var p=(Vector2)bounds.min+new Vector2((x+.5f)/read.width*bounds.size.x,(y+.5f)/read.height*bounds.size.y);Assert.IsTrue(item.Contours.Any(c=>HiddenObjectGeometry.Contains(c.Points,p)),item.Id+" visible alpha leak "+x+","+y);Assert.IsTrue(item.HitShape.Contains(p),item.Id+" visible hit leak");}
                }
                finally{rt.Dispose();}
                rows.Add(string.Join(",",item.Id,item.Contours.Sum(c=>c.Points.Count),item.Contours.Count,F(item.BakeError),F(item.HitShape.CoreSide),item.HitShape.ByteCount,F(item.FilledArea)));
            }
            Vector2 Pixel(HiddenObjectItem item,float x,float topY)=>(new Vector2(x,item.Sprite.rect.height-topY)-item.Sprite.pivot)/item.Sprite.pixelsPerUnit;
            var ring=catalog.Items.First(i=>i.Id=="silver-dial");var hole=Pixel(ring,82,35);
            foreach(var p in new[]{hole,hole+new Vector2(.025f,0),hole-new Vector2(.025f,0),hole+new Vector2(0,.025f),hole-new Vector2(0,.025f)})Assert.IsFalse(ring.HitShape.Contains(p),"ring hole "+p);
            var cup=catalog.Items.First(i=>i.Id=="amber-vessel");Assert.IsFalse(cup.HitShape.Contains(Pixel(cup,127,39)),"Current wide-vessel source handle hole, with actual pivot/PPU");
            var notch=catalog.Items.First(i=>i.Id=="teal-notch");Assert.IsFalse(notch.HitShape.Contains(Pixel(notch,90,20)),"Current source external notch");
            var islands=catalog.Items.First(i=>i.Id=="violet-tiles");Assert.IsFalse(islands.HitShape.Contains(Pixel(islands,147,47)),"Current source island gap, away from the antialiased body edge");
            Save("geometry/certified.csv",rows);
        }
        [Test] public void NativePngAlpha_AndRotatedTwentyPixelCore_AreIndependentlyCovered()
        {
            var level=FixedLayoutFixture();var plan=HiddenObjectPlan.Generate(level,1001);int visible=0,coreSamples=0;
            foreach(var item in level.Catalog.Items)
            {
                var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);_owned.Add(texture);
                Assert.IsTrue(ImageConversion.LoadImage(texture,File.ReadAllBytes(AssetDatabase.GetAssetPath(item.Sprite)),false));
                var pixels=texture.GetPixels32();var sprite=item.Sprite;
                for(int y=0;y<texture.height;y++)for(int x=0;x<texture.width;x++)if(pixels[y*texture.width+x].a>0)
                {
                    var local=(new Vector2(x+.5f,y+.5f)-sprite.pivot)/sprite.pixelsPerUnit;
                    Assert.IsTrue(item.Contours.Any(c=>HiddenObjectGeometry.Contains(c.Points,local)),item.Id+" raw PNG alpha");
                    Assert.IsTrue(item.HitShape.Contains(local),item.Id+" raw PNG hit");visible++;
                }
            }
            foreach(var spawn in plan.Spawns)
            {
                var item=plan.Items[spawn.ItemIndex];var center=HiddenObjectGeometry.Transform(item.HitShape.Core,spawn.Position,spawn.Rotation,spawn.Scale);
                float half=10*plan.Region.height/HiddenObjectPlan.PLAYFIELD_LOGICAL_HEIGHT;
                for(int y=0;y<=20;y++)for(int x=0;x<=20;x++)
                {Assert.IsTrue(HiddenObjectGeometry.ContainsVisible(item,center+new Vector2((x-10)*half/10,(y-10)*half/10),spawn.Position,spawn.Rotation,spawn.Scale),item.Id+" full rotated 20px core");coreSamples++;}
            }
            Save("geometry/independent-native-alpha-and-core.txt",new[]{"raw PNG nonzero alpha samples="+visible,"rotated 20x20 core grid samples="+coreSamples});
        }
        [Test] public void FixedLegacyViewport_RejectsInsufficientAdaptiveCertification()
        {
            var level = Fixture();
            Assert.AreEqual(HiddenObjectLayoutMode.FixedLegacy, level.LayoutMode);
            var error = Assert.Throws<HiddenObjectDiagnostic>(() => HiddenObjectPlan.Generate(level,1001));
            Assert.AreEqual("GeometryNeedsBake", error.Code);
        }
        [Test] public void GeometryTampering_IsRejected_AndLayoutBudgetDoesNotChangeInventoryTransforms()
        {
            var source = AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");
            var level = UnityEngine.Object.Instantiate(source);
            _owned.Add(level);
            var catalog=UnityEngine.Object.Instantiate(level.Catalog);_owned.Add(catalog);
            using(var so=new SerializedObject(level)){so.FindProperty("_catalog").objectReferenceValue=catalog;so.ApplyModifiedPropertiesWithoutUndo();}
            foreach (var item in catalog.Items) HiddenObjectOutlineBaker.Bake(item, level.Viewport.LogicalPixelsPerWorld);
            var options = new HiddenObjectEntryOptions(viewport: level.Viewport);
            var first=HiddenObjectPlan.Generate(level,1001,options);level.Overrides.Set(HiddenObjectSetting.CandidateBudget,true,46081);
            var second=HiddenObjectPlan.Generate(level,1001,options);Assert.AreNotEqual(first.ContentHash,second.ContentHash);
            Assert.IsTrue(first.Spawns.Select(s=>(s.ItemIndex,s.Scale,s.Rotation)).SequenceEqual(second.Spawns.Select(s=>(s.ItemIndex,s.Scale,s.Rotation))));
            using(var so=new SerializedObject(catalog)){var points=so.FindProperty("_items").GetArrayElementAtIndex(0).FindPropertyRelative("_contours").GetArrayElementAtIndex(0).FindPropertyRelative("_points");points.GetArrayElementAtIndex(0).vector2Value+=Vector2.one*.01f;so.ApplyModifiedPropertiesWithoutUndo();}
            var error=Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectPlan.Generate(level,1001,options));Assert.AreEqual("GeometrySealInvalid",error.Code);
        }
        [Test] public void Seeds60_SamePoolTasksAndField_AllConstraintsAndDifficultyCalibration()
        {
            var rows=new List<string>{HEADER};var composition=new List<string>{"tier,seed,small,medium,large,distractors,distinctD,maxRepeatD,similarD,targetBands,firstScreen,neighbours,relocations,sweeps,nativeVisibleAreaP90P10"};var failures=new List<string>();var coverage=new List<float>[3];
            for(int tier=0;tier<3;tier++)
            {
                coverage[tier]=new List<float>();var level=Fixture((HiddenObjectDifficulty)tier);
                File.WriteAllText(EVIDENCE+"calibration-"+tier+".json",JsonUtility.ToJson(level,true));
                for(int seed=1001;seed<=1020;seed++)
                {
                    try
                    {
                        var p=HiddenObjectPlan.Generate(level,seed);rows.Add(Row(((HiddenObjectDifficulty)tier).ToString(),seed,p));coverage[tier].Add(p.Density);
                        Assert.AreEqual(60+tier*0,p.Region.width);Assert.AreEqual(tier==0?60:tier==1?100:160,p.Spawns.Count);Assert.LessOrEqual(p.Report.BspNodes,47);Assert.LessOrEqual(p.Report.Leaves.Count,24);Assert.IsTrue(p.Report.Leaves.All(l=>l.Depth<=6));Assert.That(p.Report.Leaves.Sum(l=>l.Region.width*l.Region.height),Is.EqualTo(p.Region.width*p.Region.height).Within(.001));Assert.AreEqual(p.Spawns.Count,p.Report.Leaves.Sum(l=>l.Quota));Assert.Greater(p.Report.CrossLeafCount,0);Assert.That(p.Report.Leaves.Sum(l=>l.VisibleCoverage*l.Region.width*l.Region.height),Is.EqualTo(p.Density*p.Region.width*p.Region.height).Within(.01));Assert.IsTrue(p.Tasks.All(t=>t.Supply>=t.Guarantee));
                        var distractors=p.Spawns.Where(s=>p.Tasks.All(t=>!t.MatchesItem(s.ItemIndex))).ToArray();Assert.GreaterOrEqual(distractors.Select(s=>s.ItemIndex).Distinct().Count(),Math.Min(distractors.Length,(int)p.Settings[HiddenObjectSetting.DistinctDistractors]));Assert.IsTrue(distractors.GroupBy(s=>s.ItemIndex).All(g=>g.Count()<=p.Settings[HiddenObjectSetting.RepeatCap]));
                        var targetGroups=p.Items.Where((item,k)=>p.Tasks.Any(t=>t.MatchesItem(k))).SelectMany(item=>item.SimilarityGroups).ToHashSet();int similar=distractors.Count(s=>p.Items[s.ItemIndex].SimilarityGroups.Any(targetGroups.Contains));
                        Assert.AreEqual(Mathf.RoundToInt(distractors.Length*p.Settings[HiddenObjectSetting.SimilarFraction]),similar);
                        var counts=Enumerable.Range(0,3).Select(c=>p.Spawns.Count(s=>(int)p.Items[s.ItemIndex].SizeClass==c)).ToArray();
                        for(int c=0;c<3;c++)Assert.LessOrEqual(Mathf.Abs(counts[c]/(float)p.Spawns.Count-p.Settings[(HiddenObjectSetting)((int)HiddenObjectSetting.SmallRatio+c)]),p.Settings[HiddenObjectSetting.MixTolerance]+1f/p.Spawns.Count);
                        
                        composition.Add(string.Join(",",tier,seed,counts[0],counts[1],counts[2],distractors.Length,distractors.Select(s=>s.ItemIndex).Distinct().Count(),distractors.GroupBy(s=>s.ItemIndex).Max(g=>g.Count()),similar,string.Join("/",p.Report.TargetBands),string.Join("/",p.Report.FirstScreen),string.Join("/",p.Report.Neighbours),p.Report.RelocatedItems,p.Report.RelaxationSweeps,F(p.Report.VisibleAreaP90P10)));
                        foreach(var s in p.Spawns){var item=p.Items[s.ItemIndex];Assert.That(s.Scale/item.Size,Is.InRange(item.ScaleRange.x,item.ScaleRange.y));var resolved=item.Orientation.Resolve(item.Rotation,p.Settings[HiddenObjectSetting.Rotation],p.RotationDifficultyPolicy);var basis=resolved.Bases[s.OrientationChoice];Assert.That(s.Rotation,Is.InRange(basis.Angle+basis.JitterMin-1e-5f,basis.Angle+basis.JitterMax+1e-5f));Assert.AreEqual(resolved.Sample(seed,item.Id,s.InstanceId,s.SelectedProposal).Rotation,s.Rotation);}
                    }
                    catch(Exception e){if(e is HiddenObjectDiagnostic diagnostic&&!string.IsNullOrEmpty(diagnostic.Details)){Directory.CreateDirectory(EVIDENCE+"distribution/failures");File.WriteAllText(EVIDENCE+"distribution/failures/"+tier+"-"+seed+".json",diagnostic.Details);}failures.Add(tier+"/"+seed+": "+e.Message);rows.Add(tier+","+seed+",FAIL,\""+e.Message.Replace("\"","'").Replace("\n"," ")+"\"");}
                }
            }
            Save("regression/seeds-60.csv",rows);Save("regression/composition-60.csv",composition);Save("regression/seeds-60-failures.txt",failures);
            Assert.IsEmpty(failures,string.Join("\n",failures));Assert.Less(coverage[0].OrderBy(x=>x).ElementAt(10),coverage[1].OrderBy(x=>x).ElementAt(10));Assert.Less(coverage[1].OrderBy(x=>x).ElementAt(10),coverage[2].OrderBy(x=>x).ElementAt(10));
        }
        [Test] public void Stress300_FixedDeclaredField_ColdAndWarmSeeds_FiniteComplete()
        {
            typeof(HiddenObjectAuthoringWindow).Assembly.GetType("Game.HiddenObject.Editor.HiddenObjectGeometryGuard").GetMethod("ClearCache",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).Invoke(null,null);
            Save("performance/environment.json",new[]{JsonUtility.ToJson(new PerformanceEnvironment{unity=Application.unityVersion,os=SystemInfo.operatingSystem,cpu=SystemInfo.processorType,cores=SystemInfo.processorCount,memoryMB=SystemInfo.systemMemorySize,gpu=SystemInfo.graphicsDeviceName,graphics=SystemInfo.graphicsDeviceVersion},true)});
            var level=Fixture(HiddenObjectDifficulty.Hard,120);level.Overrides.Set(HiddenObjectSetting.Total,true,300);level.Overrides.Set(HiddenObjectSetting.CandidateBudget,true,230400);
            File.WriteAllText(EVIDENCE+"stress300-snapshot.json",JsonUtility.ToJson(level,true));var rows=new List<string>{HEADER};var region=level.Region;
            foreach(var seed in new[]{1001,1001,1010,1020}){var p=HiddenObjectPlan.Generate(level,seed);rows.Add(Row(rows.Count==1?"cold300":"warm300",seed,p));Save("performance/raw300.csv",rows);Assert.AreEqual(300,p.Spawns.Count);Assert.AreEqual(region,p.Region);Assert.LessOrEqual(p.Attempts,230400);Assert.IsTrue(p.Tasks.All(t=>t.Supply>=t.Guarantee));}
            long controlBefore=GC.GetAllocatedBytesForCurrentThread();var controlAllocation=new byte[8192];GC.KeepAlive(controlAllocation);long controlBytes=GC.GetAllocatedBytesForCurrentThread()-controlBefore;bool allocationValid=controlBytes>=8192;
            var start=Stopwatch.StartNew();long gc=GC.GetAllocatedBytesForCurrentThread();using var job=new HiddenObjectGenerationJob(level,1010);double construction=start.Elapsed.TotalMilliseconds,max=0;int slices=0;
            while(true){var slice=Stopwatch.StartNew();bool complete=job.Step(4096,4);max=Math.Max(max,slice.Elapsed.TotalMilliseconds);slices++;if(complete)break;}
            Save("performance/sliced300.json",new[]{JsonUtility.ToJson(new SliceMeasurement{constructionMs=construction,maxSliceMs=max,cpuDrainMs=start.Elapsed.TotalMilliseconds,allocationCounterValid=allocationValid,allocationPositiveControlBytes=controlBytes,allocatedBytes=allocationValid?GC.GetAllocatedBytesForCurrentThread()-gc:-1,slices=slices,n=job.Result.Spawns.Count},true)});
        }
        [Serializable] private sealed class PerformanceEnvironment{public string unity,os,cpu,gpu,graphics;public int cores,memoryMB;}
        [Serializable] private sealed class SliceMeasurement{public double constructionMs,maxSliceMs,cpuDrainMs;public long allocatedBytes,allocationPositiveControlBytes;public bool allocationCounterValid;public int slices,n;}
        [Test] public void InvalidCapacityBudgetsCompositionAndGeometry_AreNamedAndDoNotMutateSources()
        {
            var rows=new List<string>();
            void Case(string name,Action<HiddenObjectLevel> change,params string[] codes)
            {var l=Fixture();change(l);string before=JsonUtility.ToJson(l);var e=Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectPlan.Generate(l,1001));CollectionAssert.Contains(codes,e.Code,name+": "+e.Message);Assert.AreEqual(before,JsonUtility.ToJson(l));rows.Add(name+": "+e.Message);}
            Case("supply>N",l=>l.Overrides.Set(HiddenObjectSetting.Total,true,1),"SupplyExceedsBudget");
            Case("N>512",l=>l.Overrides.Set(HiddenObjectSetting.Total,true,513),"DifficultyInvalid");
            Case("budget1",l=>l.Overrides.Set(HiddenObjectSetting.CandidateBudget,true,1),"LayoutBudgetExhausted");
            Case("repeat capacity",l=>l.Overrides.Set(HiddenObjectSetting.RepeatCap,true,1),"DistractorCapacity");
            Case("size conflict",l=>{l.Overrides.Set(HiddenObjectSetting.SmallRatio,true,1);l.Overrides.Set(HiddenObjectSetting.MediumRatio,true,0);l.Overrides.Set(HiddenObjectSetting.LargeRatio,true,0);l.Overrides.Set(HiddenObjectSetting.MixTolerance,true,0);},"SizeMixConflict");
            Case("tiny map",l=>{using var so=new SerializedObject(l);so.FindProperty("_region").rectValue=new Rect(0,0,1,5.5f);so.ApplyModifiedPropertiesWithoutUndo();},"DensityOutsideRange","LayoutCapacity");
            Save("regression/diagnostics.txt",rows);
        }
        #endregion
    }
}
