using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "DialogueData", menuName = "Dialogue/DialogueData")]
public class DialogueData : ScriptableObject
{
    public List<DialogueEntry> entries = new List<DialogueEntry>();

    private DialogueGraph graph;
    public DialogueGraph Graph => graph ??= new DialogueGraph(entries);

    private void OnValidate() => graph = null;
    private void OnEnable() => graph = null;

    public void ReplaceEntries(List<DialogueEntry> imported)
    {
        entries = imported;
        graph = null;
    }

    // 기존 호출자가 목록을 수정해도 캐시에는 영향을 주지 않는다.
    public List<string> GetDialogueIds(int favorLevel) => new List<string>(Graph.Ids(favorLevel));
    public List<DialogueEntry> GetLines(string dialogueId) => new List<DialogueEntry>(Graph.Lines(dialogueId));
    public int GetFavorLevel(string dialogueId)
    {
        var lines = Graph.Lines(dialogueId);
        return lines.Count == 0 ? 0 : lines[0].favorLevel;
    }
}

// 임포트 검증과 실제 재생에서 같은 순서와 분기 규칙을 사용한다.
public sealed class DialogueGraph
{
    public const string End = "END";
    private readonly Dictionary<int, List<string>> levels = new Dictionary<int, List<string>>();
    private readonly Dictionary<string, List<DialogueEntry>> blocks = new Dictionary<string, List<DialogueEntry>>();
    private readonly Dictionary<string, string> next = new Dictionary<string, string>();

    public DialogueGraph(IEnumerable<DialogueEntry> entries)
    {
        var branches = new HashSet<string>();
        foreach (var line in entries)
        {
            if (line == null || string.IsNullOrEmpty(line.dialogueId)) continue;
            if (!blocks.TryGetValue(line.dialogueId, out var lines))
            {
                blocks.Add(line.dialogueId, lines = new List<DialogueEntry>());
                if (!levels.TryGetValue(line.favorLevel, out var ids))
                    levels.Add(line.favorLevel, ids = new List<string>());
                ids.Add(line.dialogueId);
            }
            lines.Add(line);
            foreach (var choice in line.Choices())
                branches.Add(choice.nextDialogueId);
        }

        foreach (var ids in levels.Values)
        {
            ids.Sort(CompareIds);
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i];
                var lines = blocks[id];
                lines.Sort((a, b) => a.sequence.CompareTo(b.sequence));
                var last = lines[lines.Count - 1];
                if (last.HasChoices) continue;

                // 기존 11열 CSV는 일반 블록만 순차 진행하고 선택 결과에서 끝난다.
                string target = last.nextId;
                if (string.IsNullOrEmpty(target) && !branches.Contains(id) && i + 1 < ids.Count)
                    target = ids[i + 1];
                if (!string.IsNullOrEmpty(target) && target != End)
                    next.Add(id, target);
            }
        }
    }

    private static int CompareIds(string a, string b)
    {
        int ax = a.LastIndexOf('_'), bx = b.LastIndexOf('_');
        if ((ax < 0) != (bx < 0)) return ax < 0 ? -1 : 1;
        if (ax >= 0)
        {
            int prefix = string.CompareOrdinal(a.Substring(0, ax), b.Substring(0, bx));
            if (prefix != 0) return prefix;
            bool an = int.TryParse(a.Substring(ax + 1), out int ai);
            bool bn = int.TryParse(b.Substring(bx + 1), out int bi);
            if (an != bn) return an ? -1 : 1;
            if (an && ai != bi) return ai.CompareTo(bi);
        }
        return string.CompareOrdinal(a, b);
    }

    public IReadOnlyList<string> Ids(int level) =>
        levels.TryGetValue(level, out var ids) ? ids : Array.Empty<string>();

    public IReadOnlyList<DialogueEntry> Lines(string id) =>
        id != null && blocks.TryGetValue(id, out var lines) ? lines : Array.Empty<DialogueEntry>();

    public string Next(string id) => next.TryGetValue(id, out var target) ? target : null;
}

[Serializable]
public class DialogueEntry
{
    public int favorLevel;
    public string dialogueId;
    public int sequence;
    public string speaker;
    [TextArea] public string text;
    public DialogueChoice choice1;
    public DialogueChoice choice2;
    public DialogueChoice choice3;
    public string nextId;

    public bool HasChoices => Valid(choice1) || Valid(choice2) || Valid(choice3);
    private static bool Valid(DialogueChoice choice) => !string.IsNullOrEmpty(choice?.text);

    public IEnumerable<DialogueChoice> Choices()
    {
        if (Valid(choice1)) yield return choice1;
        if (Valid(choice2)) yield return choice2;
        if (Valid(choice3)) yield return choice3;
    }

    public DialogueChoice FindChoice(string target)
    {
        foreach (var choice in Choices())
            if (choice.nextDialogueId == target) return choice;
        return null;
    }
}

[Serializable]
public class DialogueChoice
{
    public string text;
    public string nextDialogueId;
}
