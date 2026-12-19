#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(DialogueData))]
public class DialogueDataEditor : Editor
{
    private string csvPath;
    private string prefix;

    private void OnEnable()
    {
        string name = target.name;
        string character = name.EndsWith("_DialogueData", StringComparison.Ordinal)
            ? name.Substring(0, name.Length - "_DialogueData".Length) : "";
        foreach (var source in DialogueCsvImport.Sources)
        {
            if (character != source.character && character != source.prefix) continue;
            prefix = source.prefix;
            csvPath = source.csvPath;
            return;
        }
        prefix = character;
        csvPath = DialogueCsvImport.Folder + (character.Length == 0 ? "dialogue.csv" : character + "_dialogue.csv");
    }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("대화 CSV", EditorStyles.boldLabel);
        csvPath = EditorGUILayout.TextField("CSV 경로", csvPath);
        if (GUILayout.Button("CSV 검증 및 임포트", GUILayout.Height(30)))
            DialogueCsvImport.Apply((DialogueData)target, csvPath, prefix, automatic: false);
    }
}

internal sealed class DialogueCsvPostprocessor : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
        string[] movedAssets, string[] movedFromAssetPaths)
    {
        // CSV만 감시한다. 저장된 SO가 다시 임포트되어도 재실행하지 않는다.
        foreach (var source in DialogueCsvImport.Sources)
        {
            if (Array.IndexOf(importedAssets, source.csvPath) < 0 &&
                Array.IndexOf(movedAssets, source.csvPath) < 0) continue;

            var asset = AssetDatabase.LoadAssetAtPath<DialogueData>(source.assetPath);
            if (asset == null)
            {
                Debug.LogError($"[Dialogue] {source.csvPath}에 연결된 에셋을 찾을 수 없습니다. {source.assetPath}");
                continue;
            }
            DialogueCsvImport.Apply(asset, source.csvPath, source.prefix, automatic: true);
        }
    }
}

internal static class DialogueCsvImport
{
    private const string Lobby = "Assets/ProjectVector/Modules/Lobby/";
    internal const string Folder = Lobby + "Resources/Dialogue/";

    // 수동 임포트와 자동 임포트가 동일한 파일 및 저장 기록의 ID 접두사를 사용한다.
    internal sealed class Source
    {
        internal readonly string character, prefix, csvPath, assetPath;

        internal Source(string character, string prefix)
        {
            this.character = character;
            this.prefix = prefix;
            csvPath = Folder + character + "_Dialogue.csv";
            assetPath = Lobby + "Data/Dialogue/" + character + "_DialogueData.asset";
        }
    }

    internal static readonly Source[] Sources =
    {
        new Source("Hanbyeol_Initiator", "B"),
        new Source("Serin_Controller", "S"),
        new Source("Haeun_Sentinel", "H"),
        new Source("Dohui_Entry", "D")
    };

    internal static void Apply(DialogueData asset, string csvPath, string prefix, bool automatic)
    {
        try
        {
            var text = File.ReadAllText(csvPath, new UTF8Encoding(false, true));
            var entries = DialogueCsv.Parse(text, prefix);
            if (automatic && SameEntries(asset.entries, entries)) return;
            if (automatic && EditorUtility.IsDirty(asset))
            {
                Debug.LogWarning($"[Dialogue] {asset.name}에 저장하지 않은 수정 사항이 있어 자동 반영을 건너뜁니다. 변경 사항을 확인한 뒤 Inspector에서 CSV를 임포트하세요.", asset);
                return;
            }
            if (!automatic) Undo.RecordObject(asset, "Import dialogue CSV");
            asset.ReplaceEntries(entries);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
            Debug.Log($"[Dialogue] {csvPath} → {asset.name} ({entries.Count}행)", asset);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                   ex is ArgumentException || ex is FormatException)
        {
            Debug.LogError($"[Dialogue] {csvPath} - {ex.Message}", asset);
        }
    }

    // Unity는 비어 있는 선택지를 역직렬화할 때 null 대신 빈 객체를 만들 수 있다.
    private static bool SameEntries(List<DialogueEntry> current, List<DialogueEntry> imported)
    {
        static bool SameChoice(DialogueChoice a, DialogueChoice b) =>
            (a?.text ?? "") == (b?.text ?? "") && (a?.nextDialogueId ?? "") == (b?.nextDialogueId ?? "");

        if (current == null || current.Count != imported.Count) return false;
        for (int i = 0; i < current.Count; i++)
        {
            var a = current[i];
            var b = imported[i];
            if (a == null || a.favorLevel != b.favorLevel || a.dialogueId != b.dialogueId ||
                a.sequence != b.sequence || a.speaker != b.speaker || a.text != b.text ||
                (a.nextId ?? "") != (b.nextId ?? "") || !SameChoice(a.choice1, b.choice1) ||
                !SameChoice(a.choice2, b.choice2) || !SameChoice(a.choice3, b.choice3)) return false;
        }
        return true;
    }
}

internal static class DialogueCsv
{
    private const string Header = "FavorLevel,DialogueID,Sequence,Speaker,Text," +
        "Choice1_Text,Choice1_NextID,Choice2_Text,Choice2_NextID,Choice3_Text,Choice3_NextID";

    public static List<DialogueEntry> Parse(string source, string prefix)
    {
        var entries = new List<DialogueEntry>();
        var rows = new Dictionary<DialogueEntry, int>();
        var levels = new Dictionary<string, int>();
        int width = 0;
        foreach (var (row, fields) in ReadRows(source))
        {
            FormatException Error(string message) => new FormatException($"{row}행 - {message}");
            if (width == 0)
            {
                string header = string.Join(",", fields);
                if (!(fields.Length == 11 && header == Header) && !(fields.Length == 12 && header == Header + ",NextID"))
                    throw Error("CSV 헤더의 열 이름과 순서를 확인하세요.");
                width = fields.Length;
                continue;
            }
            if (fields.Length != width) throw Error($"{width}열이 필요합니다. 현재 {fields.Length}열입니다.");
            if (!int.TryParse(fields[0], out int level) || level < 0 || level > 5)
                throw Error("FavorLevel은 0~5 사이의 정수여야 합니다.");
            if (!int.TryParse(fields[2], out int sequence) || sequence < 1)
                throw Error("Sequence는 1 이상의 정수여야 합니다.");

            string id = fields[1];
            if (id.Length == 0 || id == DialogueGraph.End || fields[3].Length == 0 || fields[4].Length == 0)
                throw Error("DialogueID, Speaker, Text를 확인하세요.");
            if (prefix.Length == 1 && "BDSH".Contains(prefix) && !id.StartsWith(prefix, StringComparison.Ordinal))
                throw Error($"{id}의 캐릭터가 {prefix} 에셋과 다릅니다.");
            if (levels.TryGetValue(id, out int previous) && previous != level)
                throw Error($"{id}에 서로 다른 호감도가 지정되었습니다.");
            levels[id] = level;

            DialogueChoice Choice(int column)
            {
                string text = fields[column], target = fields[column + 1];
                if (text.Length == 0 && target.Length == 0) return null;
                if (text.Length == 0 || target.Length == 0)
                    throw Error($"{id}의 선택지 문구와 대상 ID를 함께 입력하세요.");
                return new DialogueChoice { text = text, nextDialogueId = target };
            }

            var line = new DialogueEntry
            {
                favorLevel = level, dialogueId = id, sequence = sequence,
                speaker = fields[3], text = fields[4],
                choice1 = Choice(5), choice2 = Choice(7), choice3 = Choice(9),
                nextId = width == 12 ? fields[11] : ""
            };
            rows.Add(line, row);
            entries.Add(line);
        }

        if (entries.Count == 0) throw new FormatException("대화 데이터가 없습니다.");
        var graph = new DialogueGraph(entries);
        var visited = new HashSet<string>();
        var path = new HashSet<string>();

        void Visit(string id)
        {
            if (visited.Contains(id)) return;
            var lines = graph.Lines(id);
            var last = lines[lines.Count - 1];
            FormatException Error(string message) => new FormatException($"{rows[last]}행 - {id} {message}");
            if (!path.Add(id)) throw Error("순환 연결입니다.");
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                if (line.sequence != i + 1)
                    throw new FormatException($"{rows[line]}행 - {id}의 Sequence가 중복되거나 누락되었습니다.");
                if (line != last && (line.HasChoices || line.nextId.Length > 0))
                    throw new FormatException($"{rows[line]}행 - {id}의 마지막 줄에만 분기를 지정할 수 있습니다.");
            }
            void Follow(string target)
            {
                if (!levels.TryGetValue(target, out int level) || level != last.favorLevel)
                    throw Error($"같은 호감도에 대상 {target}이 없습니다.");
                Visit(target);
            }
            if (last.HasChoices)
            {
                if (last.nextId.Length > 0) throw Error("선택지와 NextID를 동시에 지정할 수 없습니다.");
                var targets = new HashSet<string>();
                foreach (var choice in last.Choices())
                {
                    if (!targets.Add(choice.nextDialogueId)) throw Error("선택지 대상이 중복되었습니다.");
                    Follow(choice.nextDialogueId);
                }
            }
            else if (graph.Next(id) is string next) Follow(next);
            path.Remove(id);
            visited.Add(id);
        }

        for (int level = 0; level <= 5; level++)
        {
            var ids = graph.Ids(level);
            if (ids.Count > 0) Visit(ids[0]);
        }
        foreach (var line in entries)
            if (!visited.Contains(line.dialogueId))
                throw new FormatException($"{rows[line]}행 - {line.dialogueId}에 도달할 경로가 없습니다.");
        return entries;
    }

    // 인용 필드 안의 쉼표, 이스케이프된 큰따옴표, 여러 줄에 걸친 대사를 보존한다.
    private static IEnumerable<(int row, string[] fields)> ReadRows(string text)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        bool quoted = false, closed = false;
        int row = 1, start = 1;
        for (int i = 0; i <= text.Length; i++)
        {
            char c = i == text.Length ? '\n' : text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                c = '\n';
            }
            if (quoted)
            {
                if (i == text.Length) throw new FormatException($"{start}행 - 큰따옴표가 닫히지 않았습니다.");
                if (c != '"')
                {
                    if (c == '\n') row++;
                    field.Append(c);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else { quoted = false; closed = true; }
            }
            else if (c == ',' || c == '\n')
            {
                fields.Add(field.ToString().Trim());
                field.Clear();
                closed = false;
                if (c != '\n') continue;
                if (fields.Count != 1 || fields[0].Length > 0)
                    yield return (start, fields.ToArray());
                fields.Clear();
                start = ++row;
            }
            else if (c == '"' && field.Length == 0 && !closed) quoted = true;
            else if (closed || c == '"') throw new FormatException($"{row}행 - 큰따옴표 위치를 확인하세요.");
            else field.Append(c);
        }
    }
}
#endif
