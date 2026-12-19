namespace GTBox.Core.Runtime;

/// <summary>
/// P1-1：从只读地图快照里找「可能的隐藏路径」候选。
/// 这是启发式（不是官方数据）：以玩家当前所在格做 4 邻域可达性 BFS，把 **不可达但可通行的少量连通格** 当作候选，
/// 仅用于画赭色虚线提示；不改变地图/通行性，也不阻止正常行走。
/// </summary>
public static class RuntimeMapAnalysis
{
    public const int DefaultMaxCandidateComponent = 20;

    public static HashSet<int> FindHiddenPathCandidates(RuntimeMapSnapshot? snap, int maxComponentSize = DefaultMaxCandidateComponent)
    {
        var result = new HashSet<int>();
        if (snap is not { HasMap: true }) return result;
        var w = snap.Width;
        var h = snap.Height;
        var total = w * h;
        if (snap.PlayerX < 0 || snap.PlayerY < 0 || snap.PlayerX >= w || snap.PlayerY >= h) return result;
        var start = snap.PlayerY * w + snap.PlayerX;
        if (snap.Cells[start] != '1') return result; // 玩家不在可通行格上（过场/事件中）时不做猜测

        var reachable = new bool[total];
        var q = new Queue<int>();
        reachable[start] = true;
        q.Enqueue(start);
        while (q.Count > 0)
        {
            var i = q.Dequeue();
            var x = i % w;
            var y = i / w;
            Visit(x - 1, y); Visit(x + 1, y); Visit(x, y - 1); Visit(x, y + 1);
        }

        void Visit(int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            var j = y * w + x;
            if (reachable[j] || snap.Cells[j] != '1') return;
            reachable[j] = true;
            q.Enqueue(j);
        }

        var seen = new bool[total];
        for (var i = 0; i < total; i++)
        {
            if (reachable[i] || seen[i] || snap.Cells[i] != '1') continue;
            var comp = new List<int>();
            var cq = new Queue<int>();
            seen[i] = true;
            cq.Enqueue(i);
            while (cq.Count > 0)
            {
                var j = cq.Dequeue();
                comp.Add(j);
                var x = j % w;
                var y = j / w;
                Add(x - 1, y); Add(x + 1, y); Add(x, y - 1); Add(x, y + 1);
            }
            void Add(int x, int y)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) return;
                var k = y * w + x;
                if (seen[k] || reachable[k] || snap.Cells[k] != '1') return;
                seen[k] = true;
                cq.Enqueue(k);
            }
            if (comp.Count <= Math.Max(1, maxComponentSize))
                foreach (var j in comp) result.Add(j);
        }
        return result;
    }
}
