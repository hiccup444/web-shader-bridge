using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Fieldwork.WebShaderBridge.Editor
{
    internal sealed class Audit
    {
        public readonly Recipe recipe = new Recipe();
        public readonly List<string> errors = new List<string>();
        public readonly List<string> notes = new List<string>();
        public readonly List<string> rows = new List<string>();
        internal IEnumerable<string> SourcesFor(Material material) =>
            context != null && context.paths.TryGetValue(AssetDatabase.GetAssetPath(material), out var owners) ? owners : Enumerable.Empty<string>();

        internal bool IsUrp => urp;
        internal bool ProjectorDraw(Material material) => context != null && context.projectors.ContainsKey(material);
        internal bool ParticleDraw(Material material) => context != null && context.particles.Contains(material);
        internal readonly HashSet<Material> buildMaterials = new HashSet<Material>();
        internal readonly Dictionary<Material, string> problems = new Dictionary<Material, string>();
        internal readonly HashSet<Material> unresolved = new HashSet<Material>();
        internal readonly Dictionary<Shader, ProgramUses> programs = new Dictionary<Shader, ProgramUses>();
        readonly Dictionary<Shader, RuntimeVariant[]> registered = new();
        readonly HashSet<Shader> checkedOriginals = new();
        readonly Dictionary<Shader, Shader> candidates = new Dictionary<Shader, Shader>();
        readonly Dictionary<Shader, string> changes = new Dictionary<Shader, string>();
        readonly ShaderInputs inputs = new ShaderInputs();
        WebCompiler compiler;
        bool urp;
        GraphResources graphResources;
        readonly Dictionary<RenderPipelineAsset, WebCompiler> graphCompilers = new Dictionary<RenderPipelineAsset, WebCompiler>();
        Inventory context;
        internal readonly List<GraphIssue> graphIssues = new List<GraphIssue>();
        internal readonly HashSet<string> projectorSetup = new HashSet<string>();
        internal readonly List<string> effectNotes = new List<string>();
        internal readonly List<UrpFinding> qualityFindings = new List<UrpFinding>();
        internal readonly HashSet<Shader> rendererOnly = new HashSet<Shader>();
        internal readonly List<string> lighting = new List<string>();
        internal FallbackRule selectedRule;
        internal bool selectedProjector;
        internal string selectedResult;
        internal string selectedCode;
        internal string selectedFingerprint;
        internal string particlePreview;
        internal readonly HashSet<(Shader shader, string texture)> integerOptions = new HashSet<(Shader, string)>();
        internal readonly HashSet<Shader> unclusteredOptions = new HashSet<Shader>();
        internal readonly HashSet<Shader> webRendererOptions = new HashSet<Shader>();
        internal readonly HashSet<Shader> primaryOptions = new HashSet<Shader>();
        readonly HashSet<(string, string, Shader)> samplerNotes = new HashSet<(string, string, Shader)>();
        readonly Dictionary<(Shader, string), bool> optionalLoads = new Dictionary<(Shader, string), bool>();

        public string Text => string.Join("\n\n", errors.Select(x => "ERROR  " + x)
            .Concat(notes.Select(x => "NOTE  " + x)).Concat(rows));

        public static Audit Run(string[] scenes, bool preview, bool loose, bool interactive = false, bool writeReport = true)
        {
            var audit = new Audit();
            try
            {
                var inventory = Inventory.Collect(scenes, loose, interactive);
                audit.lighting.AddRange(inventory.lighting);
                audit.notes.AddRange(inventory.lighting);
                audit.errors.AddRange(inventory.errors);
                audit.notes.AddRange(inventory.warnings);
                audit.notes.Add("Runtime shader names and script-created keyword combinations need a player test. Register serialized material or prefab assets under Dynamic Roots.");
                if (audit.errors.Count == 0) audit.Inspect(inventory, preview, interactive);
                if (writeReport)
                {
                    Directory.CreateDirectory("Library/WebShaderBridge");
                    Recipe.Write("Library/WebShaderBridge/audit.txt", audit.Text);
                }
                return audit;
            }
            finally
            {
                audit.ReleaseCandidates();
                if (interactive) EditorUtility.ClearProgressBar();
            }
        }

        void ReleaseCandidates()
        {
            compiler?.Dispose();
            foreach (var perPipeline in graphCompilers.Values) perPipeline.Dispose();
            graphCompilers.Clear();
            foreach (var shader in candidates.Values) if (shader) Object.DestroyImmediate(shader);
            candidates.Clear();
        }

        static void ShowProgress(string label, float amount)
        {
            if (EditorUtility.DisplayCancelableProgressBar("Web Shader Bridge", label, amount)) throw new OperationCanceledException();
        }

        internal static Audit PreviewAsset(Object asset, int? pass = null, bool interactive = false, bool projector = false, bool particles = false)
        {
            var audit = new Audit();
            if (particles && !projector && !pass.HasValue)
                audit.particlePreview = "This checks the material. Check Custom Vertex Streams on the Particle System Renderer.";
            var environment = Inventory.Environment(out var pipelines);
            audit.errors.AddRange(environment.errors);
            if (audit.errors.Count != 0) return audit;
            var material = asset as Material;
            if (!material && !(asset is Shader)) throw new ArgumentException("Select a shader or material in the Project window.");
            bool temporary = !material;
            if (temporary) material = new Material((Shader)asset);
            try
            {
                audit.urp = environment.urp;
                audit.compiler = new WebCompiler(audit.urp, pipelines, interactive ? ShowProgress : (Action<string, float>)null);
                if (audit.urp) audit.graphResources = new GraphResources(pipelines);
                if (projector)
                {
                    if (!audit.urp) { audit.errors.Add("URP decal projectors need a Universal Render Pipeline asset for Web."); return audit; }
                    audit.selectedProjector = true;
                    audit.context = environment;
                    environment.projectors[material] = new HashSet<GraphCamera> { GraphCamera.Default };
                }
                audit.InspectMaterial(material, AssetDatabase.GetAssetPath(asset), true, true, !pass.HasValue && !projector,
                    pass.HasValue ? new HashSet<int> { pass.Value } : null, false);
                return audit;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                audit.Problem(true, AssetDatabase.GetAssetPath(asset) + "\n" + ex.Message, material);
                return audit;
            }
            finally
            {
                audit.ReleaseCandidates();
                if (interactive) EditorUtility.ClearProgressBar();
                if (temporary) { audit.unresolved.Clear(); Object.DestroyImmediate(material); }
            }
        }

        void Inspect(Inventory inventory, bool preview, bool interactive)
        {
            compiler = new WebCompiler(inventory.urp, progress: interactive ? ShowProgress : (Action<string, float>)null);
            urp = inventory.urp;
            context = inventory;
            if (inventory.skinned && PlayerSettings.meshDeformation.ToString() != "CPU")
            {
                string note = "These scenes or prefabs use skinned meshes. WebGL 2 uses CPU skinning. Profile animated meshes in the Web player if they depend on GPU deformation.";
                effectNotes.Add(note);
                notes.Add(note);
            }
            if (urp)
            {
                var pipelines = Inventory.WebPipelines();
                graphResources = new GraphResources(pipelines);
                foreach (var pipeline in pipelines.Where(p => p)) qualityFindings.AddRange(UrpSettings.Review(pipeline));
            }
            foreach (string path in inventory.used.OrderBy(p => p, StringComparer.Ordinal))
            {
                if (AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(ShaderVariantCollection) || path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                    foreach (var collection in AssetDatabase.LoadAllAssetsAtPath(path).OfType<ShaderVariantCollection>())
                        if (inventory.IncludesObject(path, collection)) InspectCollection(collection, path);
            }
            foreach (var entry in programs.Where(p => p.Value.collection.Count > 0))
                registered.Add(entry.Key, entry.Value.collection.OrderBy(p => (int)p.Key).SelectMany(p => p.Value).ToArray());
            var covered = new HashSet<Shader>(programs.Keys);
            var shaders = new List<Shader>();
            int index = 0;
            foreach (var item in inventory.paths.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                string path = item.Key;
                if (interactive && EditorUtility.DisplayCancelableProgressBar("Web Shader Bridge", path,
                    (float)index / inventory.paths.Count)) throw new OperationCanceledException();
                index++;
                bool used = inventory.used.Contains(path);
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                if (used && urp && type?.FullName == "UnityEngine.Rendering.VolumeProfile")
                    qualityFindings.AddRange(UrpSettings.Volumes(AssetDatabase.LoadMainAssetAtPath(path)));
                if (used && type == typeof(MonoScript) && path.StartsWith("Assets/", StringComparison.Ordinal))
                {
                    string code = ShaderSource.WithoutComments(File.ReadAllText(ShaderSource.Physical(path)));
                    if (System.Text.RegularExpressions.Regex.IsMatch(code, @"\b(?:DrawMeshInstancedIndirect|RenderMeshIndirect|DrawProceduralIndirect|RenderPrimitivesIndirect)\s*\("))
                    {
                        string note = path + " contains an indirect draw. Provide a CPU-driven mesh or particle draw on WebGL 2 if the player executes that path.";
                        effectNotes.Add(note);
                        notes.Add(note);
                    }
                }
                if (path.EndsWith(".vfx", StringComparison.OrdinalIgnoreCase))
                    Problem(used, path + ": VFX Graph needs compute shaders. Replace this effect with a Particle System (Shuriken) or a mesh animation in the Web build.");
                if (type == typeof(Shader)) { shaders.Add(AssetDatabase.LoadAssetAtPath<Shader>(path)); continue; }
                if (type == typeof(ComputeShader))
                {
                    var compute = AssetDatabase.LoadAssetAtPath<ComputeShader>(path);
                    string use = path + "\nUsed by " + string.Join(", ", item.Value);
                    if (BridgeSettings.instance.guardedCompute.Contains(compute)) notes.Add("Project supplies a Web compute alternative: " + use);
                    else Problem(used, use + "\nImplement a CPU or raster alternative, guard the dispatch, then register it under Guarded Compute.");
                }
                if (type != typeof(Material) && type != typeof(GameObject) && !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var material in inventory.MaterialsAt(path))
                {
                    if (!inventory.MaterialUse(path, material, out bool inBuild, out var owners)) continue;
                    if (inBuild) covered.Add(material.shader);
                    string label = (inBuild ? "" : "Prefab only: ") + path + " (" + material.name + ")\nUsed by " + string.Join(", ", owners);
                    inventory.featurePasses.TryGetValue(material, out var passes);
                    inventory.cameraRenderers.TryGetValue(material, out var cameras);
                    bool projector = urp && inventory.projectors.ContainsKey(material);
                    bool normal = inventory.normalDraws.Contains(material) || passes == null && !projector;
                    try { InspectMaterial(material, label, inBuild, preview, normal, passes, cameras: cameras); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { Problem(inBuild, label + "\n" + ex.Message, material); }
                }
            }
            foreach (var shader in shaders.Concat(inventory.shaderPasses.Keys).Concat(inventory.featureShaders).Where(s => s).Distinct())
            {
                string path = AssetDatabase.GetAssetPath(shader);
                graphResources?.Inspect(shader, notes);
                bool direct = inventory.paths[path].Contains(path) || inventory.directShaders.Contains(path);
                inventory.shaderPasses.TryGetValue(shader, out var overridePasses);
                bool feature = inventory.featureShaders.Contains(shader);
                if (covered.Contains(shader) && !direct && !feature && overridePasses == null) continue;
                if (inventory.used.Contains(path))
                {
                    var uses = Uses(shader);
                    uses.kept.Add(Array.Empty<string>());
                    if (direct || feature || overridePasses != null) uses.preserveOriginals = true;
                }
                var samplers = new HashSet<(string, string)>();
                var issues = new List<string>();
                var selectedFallbacks = new HashSet<string>();
                if (direct || !feature && overridePasses == null) issues.Add(compiler.Check(shader, Array.Empty<string>(), observed: samplers, selectedFallbacks: selectedFallbacks));
                if (feature)
                {
                    issues.Add(compiler.Check(shader, Array.Empty<string>(), observed: samplers, selectedFallbacks: selectedFallbacks, featureDraw: true));
                    notes.Add(path + ": a custom renderer feature references this shader. Verify its runtime pass and keyword selections in the player.");
                }
                if (overridePasses != null)
                    foreach (var draw in inventory.rendererPasses.Where(d => d.Key.target == shader))
                        foreach (int passIndex in draw.Value.Select(v => v.pass).Distinct())
                            issues.Add(PipelineCompiler(draw.Key.pipeline).Check(shader, Array.Empty<string>(), passIndex, observed: samplers, selectedFallbacks: selectedFallbacks));
                registered.TryGetValue(shader, out var variants);
                if (variants != null)
                {
                    issues.Add(CheckRegistered(shader, variants, samplers, selectedFallbacks));
                    checkedOriginals.Add(shader);
                }
                if (issues.Any(issue => issue != null)) Problem(inventory.used.Contains(path), path + "\nUsed by " +
                    string.Join(", ", inventory.paths[path]) + "\n" + string.Join("\n", issues.Where(i => i != null)) +
                    "\nUse a Web-compatible shader for the direct reference, or switch the caller to a reviewed material.");
                else
                {
                    if (inventory.used.Contains(path)) PreserveFallbacks(selectedFallbacks);
                    InspectGraph(shader, null, samplers, inventory.used.Contains(path), path, Array.Empty<string>(), direct || !feature && overridePasses == null,
                        overridePasses, feature, fallbackNames: selectedFallbacks, runtimeVariants: variants);
                    ObserveSamplers(shader, null, samplers, null);
                    rows.Add("Original shader: " + path + " [default]");
                }
            }
            var originalFailures = new Dictionary<Shader, string>();
            foreach (var entry in registered)
            {
                var shader = entry.Key;
                var uses = programs[shader];
                bool replaced = !uses.preserveOriginals && uses.kept.Count == 0 && uses.replaced.Count != 0;
                if (!replaced && checkedOriginals.Contains(shader)) continue;
                var samplers = new HashSet<(string name, string kind)>();
                var fallbacks = new HashSet<string>();
                string issue = CheckRegistered(shader, entry.Value, samplers, fallbacks, standalone: true, replaced: replaced);
                if (issue != null) originalFailures[shader] = issue;
                PreserveFallbacks(fallbacks);
                if (!replaced) ObserveSamplers(shader, null, samplers, null);
            }
            foreach (var failure in originalFailures)
            {
                var uses = programs[failure.Key];
                if (uses.preserveOriginals || uses.kept.Count != 0 || uses.replaced.Count == 0)
                    Problem(true, failure.Value + "\nFix the shader, or remove this variant from the Web collection if the player never uses it.");
            }
        }

        void InspectCollection(ShaderVariantCollection collection, string path)
        {
            using var data = new SerializedObject(collection);
            var entries = data.FindProperty("m_Shaders");
            bool recognized = entries != null && entries.isArray;
            int count = 0;
            for (int i = 0; recognized && i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                var shader = entry.FindPropertyRelative("first")?.objectReferenceValue as Shader;
                var variants = entry.FindPropertyRelative("second.variants");
                if (!shader || variants == null || !variants.isArray) { recognized = false; break; }
                var uses = Uses(shader);
                for (int j = 0; j < variants.arraySize; j++)
                {
                    var row = variants.GetArrayElementAtIndex(j);
                    var type = row.FindPropertyRelative("passType");
                    var keywords = row.FindPropertyRelative("keywords");
                    if (type == null || keywords?.propertyType != SerializedPropertyType.String) { recognized = false; break; }
                    var pass = (PassType)type.intValue;
                    var keys = keywords.stringValue.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    uses.Register(new RuntimeVariant { pass = pass, keywords = keys, collectionPath = path });
                    count++;
                }
            }
            if (recognized && count == collection.variantCount)
            {
                notes.Add(path + ": preserving " + count + " recorded pass and keyword requests for Unity's Web player build.");
                return;
            }
            foreach (var dependency in AssetDatabase.GetDependencies(path, true))
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(dependency);
                if (shader)
                {
                    Uses(shader).preserveOriginals = true;
                    Uses(shader).unreadableCollection = path;
                }
            }
            notes.Add(path + ": could not enumerate every collection entry. Keeping its original shaders. Verify the requested variants in your Web player.");
        }

        string CheckRegistered(Shader shader, IEnumerable<RuntimeVariant> variants, HashSet<(string name, string kind)> samplers, HashSet<string> fallbacks,
            bool standalone = false, bool replaced = false)
        {
            if (variants == null) return null;
            var issues = new List<string>();
            var resources = new HashSet<(string name, string kind)>();
            foreach (var row in variants)
            {
                resources.Clear();
                string failure = compiler.CheckQueue(shader, row.keywords, out _, observed: resources, selectedFallbacks: fallbacks,
                    featureDraw: true, collectionPass: row.pass, materialKeys: row.materialKeys);
                string label = "Variant in " + row.collectionPath + ": " + shader.name + " / " + row.pass +
                    " [" + (row.keywords.Length == 0 ? "default" : string.Join(" ", row.keywords)) + "]";
                if (failure != null)
                {
                    if (replaced) row.replacedOnWeb = true;
                    issues.Add(label + "\n" + failure);
                    continue;
                }
                samplers.UnionWith(resources);
                if (standalone && !replaced)
                    foreach (var texture in resources.Where(r => r.kind == "camera"))
                        notes.Add(label + " reads " + texture.name + ". Check that the camera or renderer feature supplies it before the draw.");
            }
            return issues.Count == 0 ? null : string.Join("\n", issues.Distinct());
        }

        void Problem(bool used, string message, Material material = null)
        {
            if (used)
            {
                errors.Add(message);
                if (material) { unresolved.Add(material); problems[material] = message; }
            }
            else notes.Add(message);
        }

        void InspectMaterial(Material material, string label, bool used, bool preview, bool normal = true, HashSet<int> passes = null,
            bool recordPlan = true, HashSet<int> cameras = null)
        {
            if (used && recordPlan) buildMaterials.Add(material);
            var samplers = new HashSet<(string name, string kind)>();
            var featureDraws = context?.rendererPasses.Where(entry => entry.Key.target == material).ToArray();
            var authoredFallbacks = new HashSet<string>(StringComparer.Ordinal);
            HashSet<GraphCamera> projectors = null;
            if (urp && context != null) context.projectors.TryGetValue(material, out projectors);
            var blends = projectors == null ? Array.Empty<(RenderPipelineAsset pipeline, string keyword)>() :
                UrpSettings.ProjectorBlends(Inventory.WebPipelines(), projectors, !recordPlan, (pipeline, cam) =>
                {
                    string message = "Enable Screen Space decals on " + pipeline.name + " for " + cam.name + " if this camera should show projectors.";
                    if (projectorSetup.Add(message)) notes.Add(message);
                });
            if (used && recordPlan && material.shader && projectors != null) Uses(material.shader).projector = true;
            if (projectors != null && blends.Length == 0 && !normal && passes == null)
            {
                if (used && material.shader) Uses(material.shader).preserveOriginals = true;
                rows.Add("Included: " + label + "\nNo active Web camera and renderer pair draws this projector.");
                return;
            }
            string Check(Shader shader, string[] keywords)
            {
                samplers.Clear();
                authoredFallbacks.Clear();
                var issues = new List<string>();
                foreach (var keysToCheck in MaterialVariants(shader, keywords, material.enableInstancing))
                {
                    foreach (var blend in blends)
                        issues.Add(PipelineCompiler(blend.pipeline).Check(shader, keysToCheck.Append(blend.keyword).Distinct().ToArray(),
                            observed: samplers, selectedFallbacks: authoredFallbacks, projector: true));
                    if (normal && cameras == null) issues.Add(compiler.Check(shader, keysToCheck, observed: samplers, selectedFallbacks: authoredFallbacks));
                    if (cameras != null)
                        foreach (int index in cameras.OrderBy(i => i))
                        {
                            string failure = compiler.Check(shader, keysToCheck, cameraRenderer: index, observed: samplers, selectedFallbacks: authoredFallbacks);
                            if (failure != null) issues.Add("Camera renderer " + (index < 0 ? "default" : index.ToString()) + ": " + failure);
                        }
                    if (passes != null)
                        foreach (int index in passes.OrderBy(i => i))
                        {
                            var selectedPipelines = featureDraws?.Where(d => d.Value.Any(v => v.pass == index)).Select(d => d.Key.pipeline).Distinct().ToArray();
                            var compilers = selectedPipelines != null && selectedPipelines.Length > 0 ? selectedPipelines.Select(PipelineCompiler) : new[] { compiler };
                            foreach (var scoped in compilers)
                            {
                                string failure = scoped.Check(shader, keysToCheck, index, observed: samplers, selectedFallbacks: authoredFallbacks);
                                if (failure != null) issues.Add("Renderer feature pass " + index + ": " + failure);
                            }
                        }
                }
                string summary = string.Join("\n", issues.Where(i => i != null));
                return summary.Length == 0 ? null : summary;
            }
            Shader source = material.shader;
            graphResources?.Inspect(source, notes);
            var keys = source ? DeclaredKeywords(material) : Array.Empty<string>();
            string issue = Check(source, keys);
            string authoredFallback = string.Join(", ", authoredFallbacks.OrderBy(n => n, StringComparer.Ordinal));
            RuntimeVariant[] originalVariants = null;
            if (source && used && recordPlan && registered.TryGetValue(source, out originalVariants) && issue == null)
                issue = CheckRegistered(source, originalVariants, samplers, authoredFallbacks);
            if (source && issue != null && graphResources != null) issue += graphResources.CompilerHint(source, issue);
            var settings = BridgeSettings.instance;
            var optionalTextures = settings.optionalTextures.Where(r => r != null && r.shader && r.shader == source && !string.IsNullOrEmpty(r.texture))
                .Select(r => r.texture).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var rules = settings.fallbacks.Where(r => r != null && r.material == material).ToList();
            if (rules.Count == 0) rules = settings.fallbacks.Where(r => r != null && !r.material && r.shader && r.shader == source).ToList();
            if (issue == null && authoredFallback.Length != 0)
            {
                string message = "Unity selects the shader's declared fallback " + authoredFallback + " for Web.";
                if (rules.Count > 0) issue = message + " The project has an explicit fallback rule.";
                else
                {
                    primaryOptions.Add(source);
                    if (!recordPlan || settings.primaryShaders.Contains(source))
                    {
                        issue = message + " Previewing the authored passes.";
                        if (!recordPlan && !settings.primaryShaders.Contains(source))
                        {
                            InspectGraph(source, material, samplers, used, label, keys, normal, passes, overrideQueue: material.rawRenderQueue, fallbackNames: authoredFallbacks);
                            selectedResult = "Unity uses the shader's declared fallback " + authoredFallback + " on Web.";
                            rows.Add("Original can use " + authoredFallback + ": " + label);
                            used = false;
                        }
                    }
                }
            }
            if (issue == null && !rules.Any(r => r.alwaysUseOnWeb))
            {
                if (!samplers.Any(s => optionalTextures.Contains(s.name)))
                {
                    InspectGraph(source, material, samplers, used, label, keys, normal, passes, overrideQueue: material.rawRenderQueue,
                        fallbackNames: authoredFallbacks, runtimeVariants: originalVariants);
                    ObserveSamplers(source, material, samplers, source);
                    if (used)
                    {
                        if (originalVariants != null) checkedOriginals.Add(source);
                        Uses(source).kept.AddRange(MaterialVariants(source, keys, material.enableInstancing));
                        PreserveFallbacks(authoredFallbacks);
                    }
                    if (!recordPlan)
                    {
                        selectedResult = "The original shader " + source.name + (selectedProjector ? " has a Web projector pass." : " can run on Web.");
                        DescribeParticleStreams(source, keys);
                    }
                    rows.Add("Original: " + label + "\n" + source.name + " [" + string.Join(" ", keys) + "]");
                    if (authoredFallback.Length != 0)
                        rows[rows.Count - 1] += "\nUnity selects the shader's declared fallback " + authoredFallback + " for Web.";
                    return;
                }
                issue = "The project rule removes a dependency on an optional integer texture on Web.";
                rules.Clear();
            }
            if (issue == null) issue = "The project rule requests a fallback for this Web material.";
            if (!preview) { Problem(used, label + "\n" + issue + "\nPreview a candidate or configure a fallback.", material); return; }

            if (rules.Count > 1) { Problem(used, label + "\nRemove duplicate rules for this material or shader.", material); return; }
            var rule = rules.SingleOrDefault();
            Shader target = rule?.fallback;
            bool convert = rule == null;
            string diff = "";
            string code = null;
            bool webOnly = convert && settings.webOnlyShaders.Contains(source);
            if (convert && source)
            {
                if (!candidates.TryGetValue(source, out target))
                {
                    code = compiler.CandidateSource(source, out diff, optionalTextures, webOnly, () => rendererOnly.Add(source));
                    target = code == null ? null : compiler.CreateCandidate(code);
                    candidates.Add(source, target);
                    changes.Add(source, diff);
                }
                diff = changes[source];
            }
            if (!target)
            {
                string include = issue != null && issue.IndexOf("open include", StringComparison.OrdinalIgnoreCase) >= 0 ?
                    "\nRestore the named include, install its package, or disable the material feature that uses it." : "";
                Problem(used, label + "\n" + issue + include + "\nAssign a Web raster fallback in the shader or material rule." +
                    (source && ShaderSource.NeedsCustom(ShaderSource.WithoutComments(ShaderSource.Read(source))) ? " Replace dependent GPU effects in project code." : ""), material);
                return;
            }
            var maps = rule?.properties ?? new List<PropertyMap>();
            graphResources?.Inspect(target, notes);
            var replacement = compiler.BuildMaterial(material, target, maps, rule?.keywords, convert, rule?.standardLit == true, rule?.standardParticles == true, rule?.legacyDiffuse == true);
            try
            {
                var targetKeys = DeclaredKeywords(replacement);
                RuntimeVariant[] runtimeVariants = null;
                List<RuntimeVariant> runtimeDraws = null;
                if (used && recordPlan && source && programs.TryGetValue(source, out var uses))
                {
                    if (uses.collection.Count > 0) runtimeDraws = new List<RuntimeVariant>();
                    try { runtimeVariants = ReplacementVariants(compiler, source, target, uses, targetKeys, rule?.keywords, convert, runtimeDraws); }
                    catch (ArgumentException ex)
                    {
                        Problem(true, label + "\n" + ex.Message +
                            "\nChoose a fallback with the same pass or map renamed keywords in the fallback rule. For a different pass layout, keep the source collection in the desktop build and preload a collection authored for the fallback in the Web Build Profile.", material);
                        return;
                    }
                }
                var failure = Check(target, targetKeys);
                if (failure == null) failure = CheckRegistered(target, runtimeDraws, samplers, authoredFallbacks);
                if (failure != null)
                {
                    bool canTryWeb = convert && !webOnly && compiler.vertexLimit.Contains(target);
                    if (canTryWeb) webRendererOptions.Add(source);
                    Problem(used, label + "\n" + issue + "\nCandidate failed: " + failure + (canTryWeb ?
                        "\nTry a WebGL-only copy to bypass the Desktop vertex limit, then test on the target devices." :
                        "\nChoose another fallback."), material);
                    return;
                }
                if (convert && samplers.Any(s => optionalTextures.Contains(s.name)))
                {
                    Problem(used, label + "\nThe Web copy still reads the optional integer texture. Review its includes or choose a fallback.", material);
                    return;
                }
                InspectGraph(target, material, samplers, used, label, targetKeys, normal, passes, overrideQueue: replacement.rawRenderQueue,
                    fallbackNames: authoredFallbacks, runtimeVariants: runtimeDraws);
                ObserveSamplers(target, replacement, samplers, convert ? source : null);
                string change = convert ? diff : string.Join("\n", maps.Select(m => m.from + " -> " + m.to));
                if (rule?.keywords != null)
                    foreach (var k in rule.keywords)
                        change += "\n" + (k.operation == KeywordMap.Operation.Copy ? k.from + " -> " : k.operation + " ") +
                            k.to + " (" + (replacement.IsKeywordEnabled(k.to) ? "on" : "off") + ")";
                rows.Add((convert ? "Convert: " : "Fallback: ") + label + "\n" + issue + "\n=> " + target.name + "\n" + change);
                if (!recordPlan)
                {
                    if (convert)
                        selectedResult = selectedResult == null ? "A verified Web copy of " + source.name + " is available." :
                            selectedResult + " A verified copy of the original passes is also available.";
                    else selectedResult = "The project's Web fallback for this material is " + target.name + ".";
                    DescribeParticleStreams(rule != null ? rule.fallback : source, targetKeys);
                    selectedRule = rule;
                    selectedCode = code;
                    selectedFingerprint = Recipe.Hash(inputs.Fingerprint(source) + "|" + string.Join(" ", keys) + "|" + material.enableInstancing);
                    return;
                }
                if (!used) return;
                if (source) Uses(source).replaced.AddRange(MaterialVariants(source, keys, material.enableInstancing));
                if (!convert)
                {
                    Uses(target).projector |= projectors != null;
                    Uses(target).kept.AddRange(MaterialVariants(target, targetKeys, replacement.enableInstancing));
                    PreserveFallbacks(authoredFallbacks);
                }
                var shader = convert ? source : target;
                recipe.entries.Add(new Entry
                {
                    material = AssetKey.Of(material),
                    shader = AssetKey.Of(shader),
                    convert = convert,
                    urp = convert && urp,
                    webOnly = webOnly,
                    optionalTextures = convert && optionalTextures.Length > 0 ? optionalTextures : null,
                    properties = maps,
                    legacyDiffuse = rule?.legacyDiffuse == true,
                    standardLit = rule?.standardLit == true,
                    standardParticles = rule?.standardParticles == true,
                    keywords = rule?.keywords,
                    runtimeVariants = runtimeVariants,
                    inputHash = Recipe.Hash(
                        inputs.Fingerprint(source) + "|" + inputs.Fingerprint(shader) + "|" +
                        string.Join(" ", keys) + "|" + string.Join(" ", targetKeys) + "|" + change)
                });
            }
            finally { Object.DestroyImmediate(replacement); }
        }

        void DescribeParticleStreams(Shader shader, string[] keywords)
        {
            if (particlePreview == null || !StandardParticles.StockTarget(AssetDatabase.GetAssetPath(shader))) return;
            if (keywords.Contains("_FLIPBOOKBLENDING_ON"))
                particlePreview += " Flipbook blending uses UV2 and AnimBlend for CPU particles.";
            if (keywords.Contains("_NORMALMAP"))
                particlePreview += " Normal mapping uses Normal and Tangent.";
        }

        void PreserveFallbacks(IEnumerable<string> selected)
        {
            foreach (string name in selected)
            {
                var shader = Shader.Find(name);
                if (shader) Uses(shader).preserveOriginals = true;
            }
        }

        WebCompiler PipelineCompiler(RenderPipelineAsset pipeline)
        {
            if (!graphCompilers.TryGetValue(pipeline, out var scoped)) graphCompilers[pipeline] = scoped = new WebCompiler(true, new[] { pipeline });
            return scoped;
        }

        void InspectGraph(Shader graph, Material material, IEnumerable<(string name, string kind)> samplers, bool used, string label,
            string[] keywords, bool normal, HashSet<int> passes, bool feature = false, int overrideQueue = -1,
            HashSet<string> fallbackNames = null, IEnumerable<RuntimeVariant> runtimeVariants = null)
        {
            if (graphResources == null || !graph) return;
            HashSet<GraphCamera> cameras = null;
            if (material && context != null) context.graphCameras.TryGetValue(material, out cameras);
            HashSet<GraphCamera> projectors = null;
            if (material && context != null) context.projectors.TryGetValue(material, out projectors);
            var ordinary = cameras ?? new HashSet<GraphCamera> { GraphCamera.Default };
            var draws = normal || feature ? new HashSet<GraphCamera>(ordinary) : new HashSet<GraphCamera>();
            Object consumer = material ? (Object)material : graph;
            if (passes != null && context != null) draws.UnionWith(context.sceneCameras.DefaultIfEmpty(GraphCamera.Default));
            if (projectors != null) draws.UnionWith(projectors);
            var textures = samplers.Where(s => s.kind == "camera").Select(s => s.name).Distinct().ToArray();
            if (textures.Length == 0) return;
            IEnumerable<GraphDraw> SampledDraws(RenderPipelineAsset pipeline, GraphCamera cam, string texture)
            {
                var scoped = PipelineCompiler(pipeline);
                var resources = new HashSet<(string, string)>();
                var result = new HashSet<GraphDraw>();
                var relevant = passes?.Select(pass => (pass, renderEvent: -1));
                if (passes != null && context != null)
                {
                    using var asset = new SerializedObject(pipeline);
                    var renderer = Inventory.RendererData(asset, cam.renderer, out _);
                    context.rendererPasses.TryGetValue((pipeline, renderer, consumer), out var configured);
                    relevant = configured;
                }
                var sets = MaterialVariants(graph, keywords, material && material.enableInstancing).Select(k => (k, (PassType?)null, (HashSet<string>)null));
                if (runtimeVariants != null) sets = sets.Concat(runtimeVariants.Select(v => (v.keywords, (PassType?)v.pass, v.materialKeys)));
                foreach (var (keys, pass, materialKeys) in sets)
                {
                    if (projectors != null && projectors.Contains(cam) && texture != GraphResources.Depth)
                    {
                        string blend = UrpSettings.DecalBlend(pipeline, cam.renderer);
                        if (blend != null)
                        {
                            resources.Clear();
                            scoped.CheckQueue(graph, pass.HasValue ? keys : keys.Append(blend).Distinct().ToArray(), out _,
                                observed: resources, projector: true, collectionPass: pass, materialKeys: materialKeys);
                            if (resources.Contains((texture, "camera"))) result.Add(new GraphDraw(-1, GraphDraw.AfterSkybox, true));
                        }
                    }
                    if ((feature || normal) && ordinary.Contains(cam))
                    {
                        resources.Clear();
                        scoped.CheckQueue(graph, keys, out int shaderQueue, cameraRenderer: cam.renderer, observed: resources,
                            featureDraw: feature, collectionPass: pass, materialKeys: materialKeys);
                        if (resources.Contains((texture, "camera")))
                        {
                            int queue = overrideQueue >= 0 ? overrideQueue : shaderQueue;
                            result.Add(new GraphDraw(normal ? queue : -1));
                        }
                    }
                    if (relevant == null) continue;
                    foreach (var selection in relevant)
                    {
                        resources.Clear();
                        scoped.CheckQueue(graph, keys, out _, selection.pass, cam.renderer, resources, collectionPass: pass, materialKeys: materialKeys);
                        if (resources.Contains((texture, "camera"))) result.Add(new GraphDraw(-1, selection.renderEvent));
                    }
                }
                return result;
            }
            var sources = fallbackNames?.Select(Shader.Find).Where(s => s && AssetDatabase.GetAssetPath(s).EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase)).ToArray();
            var fallbackGraph = sources?.Length == 1 && !AssetDatabase.GetAssetPath(graph).EndsWith(".shadergraph", StringComparison.OrdinalIgnoreCase) ? sources[0] : null;
            var missing = graphResources.Check(graph, textures, draws,
                material && EditorUtility.IsPersistent(material) ? material : null, sampledDraws: SampledDraws, fallbackGraph: fallbackGraph).ToArray();
            if (missing.Length == 0) return;
            var blocking = missing.Where(f => f.blocking).Select(f => f.message).Distinct().ToArray();
            if (blocking.Length != 0) Problem(used, label + "\n" + string.Join("\n", blocking), material);
            notes.AddRange(missing.Where(f => !f.blocking).Select(f => f.message).Distinct());
            if (used)
                foreach (var f in missing)
                    if (!graphIssues.Any(g => g.graph == f.graph && g.material == f.material && g.pipeline == f.pipeline && g.renderer == f.renderer && g.camera == f.camera && g.texture == f.texture && g.message == f.message)) graphIssues.Add(f);
        }

        void ObserveSamplers(Shader shader, Material material, IEnumerable<(string name, string kind)> samplers, Shader editable)
        {
            if (compiler.textureLimits.TryGetValue(shader, out var limits))
                foreach (string limit in limits.OrderBy(n => n, StringComparer.Ordinal))
                    if (!notes.Contains(limit)) notes.Add(limit);
            foreach (var (name, kind) in samplers)
            {
                if (kind == "camera") continue;
                bool unsigned = kind[0] == 'u';
                string type = unsigned ? "unsigned" : "signed";
                if (shader.FindPropertyIndex(name) >= 0)
                {
                    if (kind[0] == 's') continue;
                    var texture = material ? material.GetTexture(name) : null;
                    if (texture && texture.graphicsFormat.ToString().EndsWith(unsigned ? "_UInt" : "_SInt", StringComparison.Ordinal)) continue;
                    notes.Add((material ? material.name : shader.name) + ": " + name + " uses " + kind + ". Assign a " + type +
                        " integer-format texture before drawing this material in WebGL 2.");
                    continue;
                }
                bool optional = false;
                if (editable && (kind == "isampler2D" || kind == "usampler2D") &&
                    !optionalLoads.TryGetValue((editable, name), out optional))
                {
                    string source = ShaderSource.WithoutComments(ShaderSource.Read(editable));
                    bool unclustered = IntegerSamplers.HasUnclusteredLighting(editable, name, source);
                    if (unclustered) unclusteredOptions.Add(editable);
                    optionalLoads[(editable, name)] = optional = unclustered || IntegerSamplers.LoadType(source, name) != null;
                }
                if (optional) integerOptions.Add((editable, name));
                if (samplerNotes.Add((name, kind, editable ? editable : shader)))
                    notes.Add((editable ? editable : shader).name + ": global " + name + " uses " + kind + ". Bind a " + type +
                        " integer texture before drawing in WebGL 2." + (optional ?
                        (name == IntegerSamplers.ClusterMask && unclusteredOptions.Contains(editable) ?
                            " The lighting library provides an unclustered Web path." :
                            " If this feature is unused on Web, choose zero for its reads and preview the change.") : ""));
            }
        }

        internal static string[] DeclaredKeywords(Material material) => material.shaderKeywords
            .Where(k => material.shader.keywordSpace.FindKeyword(k).isValid)
            .OrderBy(k => k, StringComparer.Ordinal).ToArray();

        internal static IEnumerable<string[]> MaterialVariants(Shader shader, string[] keys, bool instancing)
        {
            yield return keys;
            if (instancing && shader && shader.keywordSpace.FindKeyword("INSTANCING_ON").isValid && !keys.Contains("INSTANCING_ON"))
                yield return keys.Append("INSTANCING_ON").ToArray();
        }

        internal static RuntimeVariant[] ReplacementVariants(WebCompiler compiler, Shader source, Shader target, ProgramUses uses,
            string[] targetKeys, List<KeywordMap> maps, bool convert, List<RuntimeVariant> draws = null)
        {
            if (uses.unreadableCollection != null)
                throw new ArgumentException("Unity could not read all runtime variants for " + source.name + " in " + uses.unreadableCollection + ".");
            if (uses.collection.Count == 0) return null;
            var variants = new List<RuntimeVariant>();
            var defaults = convert ? Array.Empty<string>() : targetKeys.Where(k => !source.keywordSpace.FindKeyword(k).isValid).ToArray();
            foreach (var pair in uses.collection.OrderBy(p => (int)p.Key))
            {
                var unique = new SortedDictionary<string, RuntimeVariant>(StringComparer.Ordinal);
                foreach (var request in pair.Value)
                {
                    var original = request.keywords;
                    var required = new HashSet<string>(original, StringComparer.Ordinal);
                    var material = new HashSet<string>(defaults, StringComparer.Ordinal);
                    if (!convert && maps != null)
                    {
                        foreach (var map in maps.Where(m => m.operation == KeywordMap.Operation.Copy && m.from != m.to))
                            if (required.Remove(map.from) && target.keywordSpace.FindKeyword(map.from).isValid) material.Add(map.from);
                        foreach (var map in maps)
                        {
                            if (map.operation == KeywordMap.Operation.Enable) material.Add(map.to);
                            else if (map.operation == KeywordMap.Operation.Copy && original.Contains(map.from)) required.Add(map.to);
                            else
                            {
                                required.Remove(map.to);
                                material.Remove(map.to);
                            }
                        }
                    }
                    try
                    {
                        var draw = new RuntimeVariant { pass = pair.Key, keywords = required.OrderBy(k => k, StringComparer.Ordinal).ToArray(),
                            materialKeys = material.Count == 0 ? null : material, collectionPath = request.collectionPath };
                        draws?.Add(draw);
                        foreach (var keys in compiler.FallbackKeywordSets(target, draw))
                        {
                            var variant = new RuntimeVariant { pass = pair.Key, keywords = keys, collectionPath = request.collectionPath };
                            variant.For(target);
                            unique[string.Join(" ", keys)] = variant;
                        }
                    }
                    catch (ArgumentException ex)
                    {
                        throw new ArgumentException((request.collectionPath == null ? "" : request.collectionPath + ": ") +
                            "Cannot retain " + source.name + " / " + pair.Key + " [" + string.Join(" ", original) +
                            "] on " + target.name + ": " + ex.Message, ex);
                    }
                }
                variants.AddRange(unique.Values);
            }
            return variants.ToArray();
        }

        ProgramUses Uses(Shader shader)
        {
            if (!programs.TryGetValue(shader, out var uses)) programs[shader] = uses = new ProgramUses();
            return uses;
        }
    }
}
