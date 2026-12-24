using System;
using Unity.Profiling;
using UnityEngine;

/// <summary>
/// Static, body-clear XZ navigation for a level floor. Build the graph once and attach
/// each request to it from the actual start and goal positions.
/// </summary>
public class AStarPathGrid : MonoBehaviour
{
    public enum PathResult { Failed, Complete, Projected }

    private const int MaxCells = 4096;
    private const float AttachmentRadius = 2f;
    private const float FloorGap = 0.02f;
    private const float LineRadius = 0.02f;
    private const float DiagonalCost = 1.41421356f;
    private const int Unqueued = -1;
    private const int Settled = -2;

    private static readonly ProfilerMarker InitializeMarker = new ProfilerMarker("AStarPathGrid.Initialize");
    private static readonly ProfilerMarker SearchMarker = new ProfilerMarker("AStarPathGrid.TryFindPath");
    private static readonly Vector2Int[] Directions =
    {
        new Vector2Int(1, 0), new Vector2Int(1, 1), new Vector2Int(0, 1), new Vector2Int(-1, 1),
        new Vector2Int(-1, 0), new Vector2Int(-1, -1), new Vector2Int(0, -1), new Vector2Int(1, -1)
    };

    [Header("Grid")]
    [SerializeField] private Vector2 gridSize = new Vector2(44f, 46f);
    [SerializeField] private float cellSize = 1f;

    [Header("Clearance")]
    [SerializeField] private LayerMask obstacleMask = (1 << 0) | (1 << 7); // Default and Cover
    [SerializeField] private float clearanceRadius = 0.55f;
    [SerializeField] private float bodyHeight = 2f;

    private Vector2 minimum;
    private Vector2 maximum;
    private Vector2 firstCenter;
    private float floorHeight;
    private int width;
    private int depth;
    private Vector2[] centers;
    private bool[] standable;
    private byte[] edges;
    private bool[] goalLinks;

    private float[] costs;
    private float[] scores;
    private int[] parents;
    private int[] frontier;
    private int[] frontierPositions;
    private int frontierCount;

    public bool IsReady { get; private set; }
    public int WaypointCapacity => IsReady ? centers.Length + 1 : 0;
    public float CellSize => cellSize;

    private int ExactGoalNode => centers.Length;

    private void Start()
    {
        using (InitializeMarker.Auto())
        {
            string error = ValidateConfiguration();
            if (error != null)
            {
                Debug.LogWarning($"AStarPathGrid on {name} is unavailable: {error}", this);
                return;
            }

            Vector3 position = transform.position;
            Vector2 center = XZ(position);
            minimum = center - gridSize * 0.5f;
            maximum = center + gridSize * 0.5f;
            floorHeight = position.y;
            firstCenter = center - new Vector2(width - 1, depth - 1) * (cellSize * 0.5f);

            int cellCount = width * depth;
            centers = new Vector2[cellCount];
            standable = new bool[cellCount];
            edges = new byte[cellCount];
            goalLinks = new bool[cellCount];
            costs = new float[cellCount + 1];
            scores = new float[cellCount + 1];
            parents = new int[cellCount + 1];
            frontier = new int[cellCount + 1];
            frontierPositions = new int[cellCount + 1];

            Physics.SyncTransforms();
            SampleCells();
            ConnectCells();
            IsReady = true;
        }
    }

    private string ValidateConfiguration()
    {
        if (!IsPositiveFinite(gridSize.x) || !IsPositiveFinite(gridSize.y) || !IsPositiveFinite(cellSize))
            return "Grid Size X and Z and Cell Size must be finite and positive.";

        double columns = Math.Floor((double)gridSize.x / cellSize);
        double rows = Math.Floor((double)gridSize.y / cellSize);
        if (columns < 1 || rows < 1)
            return "Grid Size must fit at least one whole cell on each axis.";
        if (columns * rows > MaxCells)
            return $"Grid Size and Cell Size produce more than {MaxCells:N0} cells. Reduce Grid Size or increase Cell Size.";

        if (!IsPositiveFinite(clearanceRadius) || !IsPositiveFinite(bodyHeight) || bodyHeight < 2d * clearanceRadius)
            return "Clearance Radius and Body Height must be finite and positive, and Body Height must fit the capsule diameter.";
        if (gridSize.x < 2d * clearanceRadius || gridSize.y < 2d * clearanceRadius)
            return "Grid Size must accommodate the clearance diameter on both axes.";

        width = (int)columns;
        depth = (int)rows;
        return null;
    }

    private static bool IsPositiveFinite(float value) => value > 0f && !float.IsInfinity(value);

    private void SampleCells()
    {
        for (int z = 0; z < depth; z++)
        for (int x = 0; x < width; x++)
        {
            int cell = Index(x, z);
            Vector2 center = firstCenter + new Vector2(x, z) * cellSize;
            centers[cell] = center;
            standable[cell] = CanStand(center);
        }
    }

    private void ConnectCells()
    {
        for (int z = 0; z < depth; z++)
        for (int x = 0; x < width; x++)
        {
            int cell = Index(x, z);
            if (!standable[cell]) continue;

            // Build each undirected edge once. The opposite direction is four slots away.
            for (int direction = 0; direction < 4; direction++)
            {
                Vector2Int offset = Directions[direction];
                int nextX = x + offset.x;
                int nextZ = z + offset.y;
                if (nextX < 0 || nextX >= width || nextZ >= depth) continue;

                int neighbor = Index(nextX, nextZ);
                if (!standable[neighbor]) continue;
                if (offset.x != 0 && offset.y != 0 && (!standable[Index(nextX, z)] || !standable[Index(x, nextZ)]))
                    continue;

                if (!SweepClear(centers[cell], centers[neighbor], clearanceRadius)) continue;
                edges[cell] |= (byte)(1 << direction);
                edges[neighbor] |= (byte)(1 << (direction + 4));
            }
        }
    }

    public int GetCellIndex(Vector3 position)
    {
        Vector2 point = XZ(position);
        if (!IsReady || !Inside(point, 0f)) return -1;
        return Index(
            LocalCell(point.x, firstCenter.x, width),
            LocalCell(point.y, firstCenter.y, depth));
    }

    public bool CanMove(Vector3 from, Vector3 to)
    {
        if (!IsReady) return false;
        Vector2 start = XZ(from);
        Vector2 end = XZ(to);
        return CanStand(start) && CanStand(end) && SweepClear(start, end, clearanceRadius);
    }

    public bool IsSolidSegmentClear(Vector3 from, Vector3 to)
    {
        return IsReady && SolidLineClear(XZ(from), XZ(to));
    }

    public PathResult TryFindPath(Vector3 startPosition, Vector3 goalPosition, Vector3[] waypoints, out int waypointCount)
    {
        using (SearchMarker.Auto())
        {
            waypointCount = 0;
            if (!IsReady || waypoints == null || waypoints.Length < WaypointCapacity) return PathResult.Failed;

            Vector2 start = XZ(startPosition);
            Vector2 goal = XZ(goalPosition);
            if (!Inside(goal, 0f) || !CanStand(start)) return PathResult.Failed;

            bool exactGoal = CanStand(goal);
            int preferredProjection = CollectGoalLinks(goal, exactGoal);
            if (preferredProjection == Unqueued) return PathResult.Failed;

            frontierCount = 0;
            Array.Fill(frontierPositions, Unqueued);
            SeedStartLinks(start, goal, preferredProjection);
            int endpoint = Search(goal, preferredProjection);
            if (endpoint == Unqueued) return PathResult.Failed;

            waypointCount = WritePath(endpoint, goal, waypoints);
            return exactGoal ? PathResult.Complete : PathResult.Projected;
        }
    }

    private int CollectGoalLinks(Vector2 goal, bool exactGoal)
    {
        Array.Clear(goalLinks, 0, goalLinks.Length);
        LocalBounds(goal, out int left, out int right, out int bottom, out int top);

        int best = Unqueued;
        float bestDistance = float.PositiveInfinity;
        for (int z = bottom; z <= top; z++)
        for (int x = left; x <= right; x++)
        {
            int cell = Index(x, z);
            if (!standable[cell]) continue;
            Vector2 center = centers[cell];
            float distance = (center - goal).sqrMagnitude;
            if (distance > AttachmentRadius * AttachmentRadius) continue;

            goalLinks[cell] = exactGoal
                ? SweepClear(center, goal, clearanceRadius)
                : SolidLineClear(center, goal);
            if (goalLinks[cell] && RanksBefore(cell, distance, best, bestDistance))
            {
                best = cell;
                bestDistance = distance;
            }
        }
        return exactGoal && best != Unqueued ? ExactGoalNode : best;
    }

    private void SeedStartLinks(Vector2 start, Vector2 goal, int preferred)
    {
        LocalBounds(start, out int left, out int right, out int bottom, out int top);
        for (int z = bottom; z <= top; z++)
        for (int x = left; x <= right; x++)
        {
            int cell = Index(x, z);
            if (!standable[cell]) continue;
            Vector2 center = centers[cell];
            float distance = (center - start).sqrMagnitude;
            if (distance <= AttachmentRadius * AttachmentRadius && SweepClear(start, center, clearanceRadius))
                Relax(cell, Unqueued, Mathf.Sqrt(distance), Heuristic(cell, goal, preferred));
        }
    }

    private int Search(Vector2 goal, int preferred)
    {
        bool exactGoal = preferred == ExactGoalNode;
        int fallback = Unqueued;
        float fallbackDistance = float.PositiveInfinity;
        while (frontierCount > 0)
        {
            int cell = PopFrontier();
            if (cell == preferred) return cell;

            if (goalLinks[cell])
            {
                float distance = (centers[cell] - goal).sqrMagnitude;
                if (exactGoal)
                    Relax(ExactGoalNode, cell, costs[cell] + Mathf.Sqrt(distance), 0f);
                else if (RanksBefore(cell, distance, fallback, fallbackDistance))
                {
                    fallback = cell;
                    fallbackDistance = distance;
                }
            }

            int x = cell % width;
            int z = cell / width;
            for (int direction = 0; direction < Directions.Length; direction++)
            {
                if ((edges[cell] & (1 << direction)) == 0) continue;

                Vector2Int offset = Directions[direction];
                int neighbor = Index(x + offset.x, z + offset.y);
                float stepCost = cellSize * ((direction & 1) == 0 ? 1f : DiagonalCost);
                Relax(neighbor, cell, costs[cell] + stepCost, Heuristic(neighbor, goal, preferred));
            }
        }
        return fallback;
    }

    private float Heuristic(int cell, Vector2 goal, int preferred)
    {
        if (preferred == ExactGoalNode) return Vector2.Distance(centers[cell], goal);

        int x = Mathf.Abs(cell % width - preferred % width);
        int z = Mathf.Abs(cell / width - preferred / width);
        int diagonals = Mathf.Min(x, z);
        return (Mathf.Max(x, z) - diagonals + diagonals * DiagonalCost) * cellSize;
    }

    private int WritePath(int endpoint, Vector2 goal, Vector3[] waypoints)
    {
        int count = 0;
        for (int cell = endpoint; cell != Unqueued; cell = parents[cell])
            count++;

        int index = count;
        for (int cell = endpoint; cell != Unqueued; cell = parents[cell])
        {
            Vector2 point = cell == ExactGoalNode ? goal : centers[cell];
            waypoints[--index] = AtHeight(point, floorHeight);
        }
        return count;
    }

    private void Relax(int node, int parent, float cost, float heuristic)
    {
        int position = frontierPositions[node];
        if (position == Settled || (position >= 0 && cost >= costs[node])) return;

        costs[node] = cost;
        scores[node] = cost + heuristic;
        parents[node] = parent;
        if (position == Unqueued)
        {
            position = frontierCount++;
            frontier[position] = node;
            frontierPositions[node] = position;
        }

        while (position > 0)
        {
            int above = (position - 1) / 2;
            if (!ComesBefore(node, frontier[above])) break;
            SwapFrontier(position, above);
            position = above;
        }
    }

    private int PopFrontier()
    {
        int best = frontier[0];
        frontierCount--;
        if (frontierCount > 0)
        {
            frontier[0] = frontier[frontierCount];
            frontierPositions[frontier[0]] = 0;

            int position = 0;
            for (int child = 1; child < frontierCount; child = position * 2 + 1)
            {
                int right = child + 1;
                if (right < frontierCount && ComesBefore(frontier[right], frontier[child]))
                    child = right;
                if (!ComesBefore(frontier[child], frontier[position])) break;
                SwapFrontier(position, child);
                position = child;
            }
        }

        frontierPositions[best] = Settled;
        return best;
    }

    private bool ComesBefore(int node, int other) => RanksBefore(node, scores[node], other, scores[other]);

    private static bool RanksBefore(int node, float distance, int other, float otherDistance)
    {
        return distance < otherDistance || (distance == otherDistance && node < other);
    }

    private void SwapFrontier(int first, int second)
    {
        (frontier[first], frontier[second]) = (frontier[second], frontier[first]);
        frontierPositions[frontier[first]] = first;
        frontierPositions[frontier[second]] = second;
    }

    private bool CanStand(Vector2 point) => Inside(point, clearanceRadius) && !OverlapsSolid(point, clearanceRadius);

    private bool Inside(Vector2 point, float inset)
    {
        return point.x >= minimum.x + inset && point.x <= maximum.x - inset
            && point.y >= minimum.y + inset && point.y <= maximum.y - inset;
    }

    private bool SolidLineClear(Vector2 from, Vector2 to)
    {
        float radius = Mathf.Min(LineRadius, clearanceRadius);
        return !OverlapsSolid(from, radius) && !OverlapsSolid(to, radius) && SweepClear(from, to, radius);
    }

    private bool OverlapsSolid(Vector2 point, float radius)
    {
        Capsule(point, radius, out Vector3 bottom, out Vector3 top);
        return Physics.CheckCapsule(bottom, top, radius, obstacleMask, QueryTriggerInteraction.Ignore);
    }

    private bool SweepClear(Vector2 from, Vector2 to, float radius)
    {
        Vector2 delta = to - from;
        float distance = delta.magnitude;
        if (distance == 0f) return true;

        Capsule(from, radius, out Vector3 bottom, out Vector3 top);
        return !Physics.CapsuleCast(bottom, top, radius, AtHeight(delta / distance, 0f), distance,
            obstacleMask, QueryTriggerInteraction.Ignore);
    }

    private void Capsule(Vector2 point, float radius, out Vector3 bottom, out Vector3 top)
    {
        bottom = AtHeight(point, floorHeight + FloorGap + radius);
        top = AtHeight(point, floorHeight + FloorGap + bodyHeight - radius);
    }

    private int Index(int x, int z) => z * width + x;

    private int LocalCell(float coordinate, float first, int count)
    {
        return Mathf.FloorToInt(Mathf.Clamp((coordinate - first) / cellSize + 0.5f, 0f, count - 1));
    }

    private void LocalBounds(Vector2 point, out int left, out int right, out int bottom, out int top)
    {
        left = LocalCell(point.x - AttachmentRadius, firstCenter.x, width);
        right = LocalCell(point.x + AttachmentRadius, firstCenter.x, width);
        bottom = LocalCell(point.y - AttachmentRadius, firstCenter.y, depth);
        top = LocalCell(point.y + AttachmentRadius, firstCenter.y, depth);
    }

    private static Vector2 XZ(Vector3 point) => new Vector2(point.x, point.z);

    private static Vector3 AtHeight(Vector2 point, float height) => new Vector3(point.x, height, point.y);

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(transform.position, new Vector3(gridSize.x, 0f, gridSize.y));
        if (!IsReady) return;

        Gizmos.color = Color.red;
        Vector3 size = new Vector3(cellSize * 0.85f, 0.04f, cellSize * 0.85f);
        for (int cell = 0; cell < standable.Length; cell++)
        {
            if (!standable[cell]) Gizmos.DrawCube(AtHeight(centers[cell], floorHeight + FloorGap), size);
        }
    }
}
