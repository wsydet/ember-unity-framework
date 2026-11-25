using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Ember.BuildPipeline.Editor
{
    [Serializable]
    public sealed class EmberBuildEnvironment
    {
        public string id = "dev", displayName = "Dev";
        public List<EmberBuildParameter> parameters = new();
    }

    [Serializable]
    public sealed class EmberBuildSettings
    {
        public int schemaVersion = 1;
        public List<EmberBuildEnvironment> environments = new() { new EmberBuildEnvironment() };
        public string appVersion = "0.1.0";
        public int resourceRevision;
        public string defaultEnvironmentId = "dev";
        public EmberBuildType defaultBuildType;
        public string outputRoot = "Builds/Ember";

        public string ResourceVersion => appVersion + "." + resourceRevision.ToString(CultureInfo.InvariantCulture);

        public void Validate()
        {
            if (schemaVersion != 1) throw new FormatException("不支持的构建配置 schema；请保留原文件。 ");
            ValidateVersion(appVersion, resourceRevision);
            if (environments == null || environments.Count == 0 || environments.Count > 64) throw new FormatException("需要 1—64 个环境。");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var environment in environments)
            {
                if (environment == null || !Regex.IsMatch(environment.id ?? "", "^[a-z][a-z0-9_-]{0,31}$") || !ids.Add(environment.id))
                    throw new FormatException("环境 ID 非法或重复：" + environment?.id);
                if (string.IsNullOrWhiteSpace(environment.displayName) || environment.displayName.Length > 128) throw new FormatException("环境显示名不能为空且最多128字符。");
                var keys = new HashSet<string>(StringComparer.Ordinal);
                if (environment.parameters == null || environment.parameters.Count > 128) throw new FormatException("环境参数最多128项。");
                foreach (var parameter in environment.parameters)
                    if (parameter == null || string.IsNullOrWhiteSpace(parameter.key) || parameter.key.Length > 128 ||
                        (parameter.value?.Length ?? 0) > 4096 || !keys.Add(parameter.key)) throw new FormatException("参数 key 为空、重复或内容超长。");
            }
            if (!ids.Contains("dev")) throw new FormatException("内置 dev ID 不得删除/改名。");
            if (!ids.Contains(defaultEnvironmentId ?? "")) throw new FormatException("默认环境已失效，请重新选择。");
            if (!Enum.IsDefined(typeof(EmberBuildType), defaultBuildType)) throw new FormatException("未知 Build Type。");
            if (string.IsNullOrWhiteSpace(outputRoot)) throw new FormatException("输出根不能为空。");
        }

        public static void ValidateVersion(string version, int revision)
        {
            if (!Regex.IsMatch(version ?? "", "^(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)\\.(0|[1-9][0-9]*)$"))
                throw new FormatException("AppVersion 必须为无前导零的三段版本，例如 1.2.3。");
            if (version.Split('.').Any(part => !ushort.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
                throw new FormatException("AppVersion 每段必须在 0—65535。");
            if (revision < 0) throw new FormatException("ResourceRevision 必须为非负 Int32，第四段不是流水号。");
        }
    }
}
