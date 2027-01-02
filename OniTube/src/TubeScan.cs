using System.Collections.Generic;

namespace OniTube
{
    // 按原版复制人的有向导航连接巡检，弯管和穿墙段由游戏决定是否可通行。
    internal sealed class TubeScan
    {
        internal int End;
        internal int Exit = -1;
        internal int ExitCount;
        internal bool Connected;

        internal static TubeScan Inspect(int entrance, int port, NavGrid.Link[] links, int stride)
        {
            var result = new TubeScan { End = port };
            var pending = new Queue<int>();
            var visited = new HashSet<int>();
            var exits = new HashSet<int>();
            pending.Enqueue(entrance);
            while (pending.Count > 0)
            {
                int cell = pending.Dequeue();
                if (cell != entrance) result.End = cell;
                var start = cell == entrance ? NavType.Floor : NavType.Tube;
                for (int i = cell * stride; i < (cell + 1) * stride; i++)
                {
                    var edge = links[i];
                    if (edge.link < 0) break;
                    if (edge.startNavType != start || edge.link == entrance) continue;
                    if (edge.endNavType == NavType.Tube)
                    {
                        if (cell == entrance && edge.link != port) continue;
                        if (visited.Add(edge.link)) pending.Enqueue(edge.link);
                    }
                    // 发射口也有一条返回本地地面的边，不能把原地退出算作可用出口。
                    else if (cell != entrance && cell != port && exits.Add(cell))
                    {
                        result.ExitCount++;
                        if (result.Exit < 0) result.Exit = cell;
                    }
                }
            }
            result.Connected = visited.Count != 0;
            return result;
        }
    }
}
