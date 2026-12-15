using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TheEmptying.Core.Modules;

namespace TheEmptying.Core.Content
{
    /// <summary>
    /// Loads content from an ordered list of source folders (core first, then
    /// mods in the player's order), validates it, and returns the database plus
    /// a report. Each source folder has an optional mod.json manifest and a Data
    /// folder of JSON files, each holding a type name and a list of items.
    /// </summary>
    public sealed class ContentLoader
    {
        private sealed class ContentFile
        {
            [JsonProperty("type")]
            public string Type { get; set; }

            [JsonProperty("items")]
            public List<JObject> Items { get; set; }
        }

        private readonly ContentTypeRegistry _types;
        private readonly ErrorMode _errorMode;

        public ContentLoader(ContentTypeRegistry types, ErrorMode errorMode)
        {
            _types = types ?? throw new ArgumentNullException(nameof(types));
            _errorMode = errorMode;
        }

        public (ContentDatabase Database, ContentLoadReport Report) Load(
            IEnumerable<string> sourceFolders,
            IEnumerable<string> requiredModuleIds = null,
            IEnumerable<ContentAssetDefinition> assetDefinitions = null,
            IEnumerable<ContentValidationProblem> extraProblems = null)
        {
            var database = new ContentDatabase();
            var report = new ContentLoadReport();

            if (extraProblems != null)
            {
                report.Problems.AddRange(extraProblems);
            }

            foreach (string folder in sourceFolders ?? Enumerable.Empty<string>())
            {
                LoadSource(folder, database, report);
            }

            LoadAssetDefinitions(assetDefinitions, database, report);

            ResolveReferences(database, report);
            CheckRequiredModuleManifests(database, report, requiredModuleIds);

            report.Overrides.AddRange(database.Overrides);

            if (_errorMode == ErrorMode.Development && report.HasErrors)
            {
                string message = string.Join("\n", report.Problems.Select(p => p.ToString()));
                throw new ContentValidationException($"Content validation failed:\n{message}", report);
            }

            return (database, report);
        }

        private void LoadSource(string folder, ContentDatabase database, ContentLoadReport report)
        {
            string manifestPath = Path.Combine(folder, "mod.json");
            string trimmedFolder = folder.TrimEnd('/', '\\');
            string sourceId = Path.GetFileName(trimmedFolder);

            if (File.Exists(manifestPath))
            {
                try
                {
                    SourceManifest manifest = JsonConvert.DeserializeObject<SourceManifest>(File.ReadAllText(manifestPath));
                    if (!string.IsNullOrEmpty(manifest?.Id))
                    {
                        sourceId = manifest.Id;
                    }
                }
                catch (Exception ex)
                {
                    report.Problems.Add(new ContentValidationProblem(sourceId, "mod.json", null, null, $"Malformed source manifest: {ex.Message}"));
                }
            }

            string dataFolder = Path.Combine(folder, "Data");
            if (!Directory.Exists(dataFolder))
            {
                return;
            }

            foreach (string file in Directory.GetFiles(dataFolder, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                LoadFile(file, sourceId, database, report);
            }
        }

        private void LoadFile(string filePath, string sourceId, ContentDatabase database, ContentLoadReport report)
        {
            string fileName = Path.GetFileName(filePath);

            string json;
            try
            {
                json = File.ReadAllText(filePath);
            }
            catch (Exception ex)
            {
                report.Problems.Add(new ContentValidationProblem(sourceId, fileName, null, null, $"Could not read file: {ex.Message}"));
                return;
            }

            ContentFile contentFile;
            try
            {
                contentFile = JsonConvert.DeserializeObject<ContentFile>(json);
            }
            catch (Exception ex)
            {
                report.Problems.Add(new ContentValidationProblem(sourceId, fileName, null, null, $"Malformed file: {ex.Message}"));
                return;
            }

            if (contentFile == null || string.IsNullOrEmpty(contentFile.Type))
            {
                report.Problems.Add(new ContentValidationProblem(sourceId, fileName, null, "type", "Missing or empty 'type'."));
                return;
            }

            if (!_types.TryGet(contentFile.Type, out ContentTypeDefinition typeDef))
            {
                report.Problems.Add(new ContentValidationProblem(sourceId, fileName, null, "type", $"Unknown content type '{contentFile.Type}'."));
                return;
            }

            if (contentFile.Items == null)
            {
                return;
            }

            foreach (JObject itemJson in contentFile.Items)
            {
                LoadItem(itemJson, typeDef, sourceId, fileName, database, report);
            }
        }

        private void LoadItem(JObject itemJson, ContentTypeDefinition typeDef, string sourceId, string fileName, ContentDatabase database, ContentLoadReport report)
        {
            ContentDefinition definition;
            try
            {
                definition = (ContentDefinition)itemJson.ToObject(typeDef.ClrType);
            }
            catch (Exception ex)
            {
                report.Problems.Add(new ContentValidationProblem(sourceId, fileName, null, null, $"Could not parse item: {ex.Message}"));
                return;
            }

            if (definition == null || string.IsNullOrEmpty(definition.Id))
            {
                report.Problems.Add(new ContentValidationProblem(sourceId, fileName, null, "id", "Item is missing an Id."));
                return;
            }

            int problemCountBefore = report.Problems.Count;
            var context = new ContentValidationContext(database, sourceId, fileName, report.Problems);
            typeDef.Validator?.Invoke(definition, context);
            bool hadProblem = report.Problems.Count > problemCountBefore;

            if (hadProblem && _errorMode == ErrorMode.Release)
            {
                return;
            }

            database.Set(typeDef.TypeName, definition, sourceId, fileName);
        }

        /// <summary>
        /// Adds content built from the player's own ScriptableObject content assets
        /// (in the shipped game) alongside the JSON sources. An Id already in the
        /// database, from a JSON source or an earlier asset, is a duplicate-Id error
        /// rather than a silent override - unlike the JSON path's load-order
        /// override, since these aren't ordered mod sources.
        /// </summary>
        private void LoadAssetDefinitions(IEnumerable<ContentAssetDefinition> assetDefinitions, ContentDatabase database, ContentLoadReport report)
        {
            if (assetDefinitions == null)
            {
                return;
            }

            var seenInThisPass = new HashSet<(string TypeName, string Id)>();

            foreach (ContentAssetDefinition asset in assetDefinitions)
            {
                ContentDefinition definition = asset.Definition;
                if (definition == null || string.IsNullOrEmpty(definition.Id))
                {
                    report.Problems.Add(new ContentValidationProblem(asset.SourceId, asset.SourceFile, null, "id", "Item is missing an Id."));
                    continue;
                }

                if (!_types.TryGet(asset.TypeName, out ContentTypeDefinition typeDef))
                {
                    report.Problems.Add(new ContentValidationProblem(asset.SourceId, asset.SourceFile, definition.Id, "type", $"Unknown content type '{asset.TypeName}'."));
                    continue;
                }

                int problemCountBefore = report.Problems.Count;

                bool isDuplicate = database.TryGet(asset.TypeName, definition.Id, out _) || !seenInThisPass.Add((asset.TypeName, definition.Id));
                if (isDuplicate)
                {
                    report.Problems.Add(new ContentValidationProblem(asset.SourceId, asset.SourceFile, definition.Id, "id", $"Duplicate Id '{definition.Id}' across content assets and data sources."));
                }

                var context = new ContentValidationContext(database, asset.SourceId, asset.SourceFile, report.Problems);
                typeDef.Validator?.Invoke(definition, context);

                bool hadProblem = report.Problems.Count > problemCountBefore;
                if (hadProblem && _errorMode == ErrorMode.Release)
                {
                    continue;
                }

                database.Set(asset.TypeName, definition, asset.SourceId, asset.SourceFile);
            }
        }

        private void ResolveReferences(ContentDatabase database, ContentLoadReport report)
        {
            foreach (string typeName in _types.TypeNames)
            {
                foreach (ContentEntry entry in database.ListByType(typeName))
                {
                    ResolveReferencesOn(entry.Definition, entry.Definition, entry, database, report);
                }
            }
        }

        /// <summary>
        /// Checks every ContentRef&lt;&gt; property on target against the
        /// database (deferred until every source is loaded, so load order
        /// never matters), reporting a dangling reference against the
        /// owning definition's own Id. Also looks one list deep - target's
        /// own List&lt;&gt; properties (R28: BuildingContent.Materials, a
        /// list of small requirement structs each holding its own
        /// ContentRef&lt;&gt;) - since that's as deep as any content type
        /// needs so far.
        /// </summary>
        private void ResolveReferencesOn(ContentDefinition owner, object target, ContentEntry entry, ContentDatabase database, ContentLoadReport report)
        {
            if (target == null)
            {
                return;
            }

            foreach (PropertyInfo prop in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                if (prop.PropertyType.IsGenericType && prop.PropertyType.GetGenericTypeDefinition() == typeof(ContentRef<>))
                {
                    CheckContentRef(owner, prop, prop.GetValue(target), entry, database, report);
                    continue;
                }

                if (ReferenceEquals(target, owner) && prop.PropertyType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(prop.PropertyType))
                {
                    if (prop.GetValue(target) is IEnumerable elements)
                    {
                        foreach (object element in elements)
                        {
                            ResolveReferencesOn(owner, element, entry, database, report);
                        }
                    }
                }
            }
        }

        private void CheckContentRef(ContentDefinition owner, PropertyInfo prop, object refValue, ContentEntry entry, ContentDatabase database, ContentLoadReport report)
        {
            var refId = (string)prop.PropertyType.GetProperty("Id").GetValue(refValue);
            if (string.IsNullOrEmpty(refId))
            {
                return;
            }

            Type targetClrType = prop.PropertyType.GetGenericArguments()[0];
            bool resolved = _types.TryGetTypeNameForClrType(targetClrType, out string targetTypeName)
                             && database.TryGet(targetTypeName, refId, out _);

            if (!resolved)
            {
                report.Problems.Add(new ContentValidationProblem(entry.SourceId, entry.SourceFile, owner.Id, prop.Name, $"References '{refId}', which does not exist."));
            }
        }

        private void CheckRequiredModuleManifests(ContentDatabase database, ContentLoadReport report, IEnumerable<string> requiredModuleIds)
        {
            if (requiredModuleIds == null)
            {
                return;
            }

            foreach (string moduleId in requiredModuleIds)
            {
                if (!database.TryGet(BuiltInContentTypes.ModuleManifestTypeName, moduleId, out _))
                {
                    report.Problems.Add(new ContentValidationProblem(null, null, moduleId, "manifest", $"Module '{moduleId}' has no manifest in the data."));
                }
            }
        }
    }
}
