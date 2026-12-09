using System;
using System.Collections.Generic;
using UnityEngine;

namespace Rulebreakers.PuzzleGen
{
    public enum PieceType
    {
        Pawn,
        Rook,
        Knight,
        Bishop
    }

    public enum TileKind
    {
        Floor,
        Wall,
        Gap,
        Start,
        Goal,
        SwitchRook,
        SwitchBishop
    }

    [Serializable]
    public struct GridPos : IEquatable<GridPos>
    {
        public int x;
        public int y;

        public GridPos(int x, int y)
        {
            this.x = x;
            this.y = y;
        }

        public bool Equals(GridPos other) => x == other.x && y == other.y;
        public override bool Equals(object obj) => obj is GridPos other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(x, y);
        public static bool operator ==(GridPos a, GridPos b) => a.Equals(b);
        public static bool operator !=(GridPos a, GridPos b) => !a.Equals(b);
    }

    public class ChessPuzzleGenerator : MonoBehaviour
    {
        [Header("Escher Terrain Grid")]
        [Min(7)] public int width = 10;
        [Min(7)] public int height = 10;
        public float tileSize = 1.2f;
        public float escherStepHeight = 0.35f;
        public bool addRuinedPillars = true;
        public bool enableAtmosphericFog = true;
        public int seed = 777;

        [Header("Hard Puzzle Rules")]
        [Range(0.20f, 0.45f)] public float wallDensity = 0.28f;
        [Range(0.12f, 0.32f)] public float gapDensity = 0.20f;
        [Range(1, 4)] public int requiredSealCount = 3;
        [Min(6)] public int minSolutionMoves = 11;
        public int maxGenerationAttempts = 220;

        private TileKind[,] _grid;
        private float[,] _elevationOffset;
        private readonly Dictionary<GridPos, GameObject> _tileObjects = new Dictionary<GridPos, GameObject>();
        private readonly List<GameObject> _decorObjects = new List<GameObject>();
        private readonly List<GridPos> _sealPositions = new List<GridPos>();
        private readonly HashSet<int> _activatedSealIndices = new HashSet<int>();

        private GridPos _startPos;
        private GridPos _goalPos;

        public GridPos StartPos => _startPos;
        public GridPos GoalPos => _goalPos;
        public int TotalSeals => _sealPositions.Count;
        public int ActivatedSeals => _activatedSealIndices.Count;
        public bool IsGoalUnlocked => _activatedSealIndices.Count >= _sealPositions.Count;

        public event Action OnPuzzleGenerated;

        private void Start()
        {
            SetupAtmosphere();
            GeneratePuzzle();
        }

        private void SetupAtmosphere()
        {
            if (!enableAtmosphericFog) return;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.13f, 0.15f, 0.20f);
            RenderSettings.fogDensity = 0.028f;
        }

        [ContextMenu("Generate New Tough Puzzle")]
        public void GeneratePuzzle()
        {
            ClearSpawnedObjects();

            seed = Mathf.Abs(Guid.NewGuid().GetHashCode());
            if (seed == 0) seed = 4099;

            System.Random rng = new System.Random(seed);

            for (int attempt = 0; attempt < maxGenerationAttempts; attempt++)
            {
                BuildCandidateLayout(rng, requiredSealCount);
                if (IsSolvableWithSeals(minSolutionMoves, out int bestMoves))
                {
                    SpawnEscherTerrain();
                    Debug.Log($"[Rulebreakers] Tough Puzzle Generated (Seed: {seed}, Seals: {_sealPositions.Count}, Optimal Moves: {bestMoves}).");
                    OnPuzzleGenerated?.Invoke();
                    return;
                }
            }

            int relaxedMoves = Mathf.Max(6, minSolutionMoves - 4);
            for (int attempt = 0; attempt < maxGenerationAttempts; attempt++)
            {
                BuildCandidateLayout(rng, Mathf.Max(2, requiredSealCount - 1));
                if (IsSolvableWithSeals(relaxedMoves, out int bestMoves))
                {
                    SpawnEscherTerrain();
                    Debug.Log($"[Rulebreakers] Tough Puzzle (Pass 2) Generated (Seed: {seed}, Seals: {_sealPositions.Count}, Optimal Moves: {bestMoves}).");
                    OnPuzzleGenerated?.Invoke();
                    return;
                }
            }

            BuildStructuredFallbackLayout(rng);
            SpawnEscherTerrain();
            Debug.LogWarning($"[Rulebreakers] Used structured multi-seal fallback layout (Seed: {seed}).");
            OnPuzzleGenerated?.Invoke();
        }

        public TileKind GetTileKind(GridPos pos) => _grid[pos.x, pos.y];

        /// <summary>
        /// Computes where a horizontal Rook slide (dx != 0) ends.
        /// If no Wall blocks it before the board edge, fellOff is true and targetPos is outside the grid.
        /// </summary>
        public GridPos ResolveHorizontalRookSlide(GridPos from, int dx, out bool fellOff)
        {
            fellOff = false;
            int cx = from.x + dx;
            int cy = from.y;
            GridPos lastSafe = from;

            while (InBounds(cx, cy))
            {
                TileKind kind = _grid[cx, cy];
                if (kind == TileKind.Wall || kind == TileKind.Gap)
                {
                    return lastSafe;
                }

                lastSafe = new GridPos(cx, cy);
                cx += dx;
            }

            // Reached the edge of the grid without a wall to stop it -> falls off
            fellOff = true;
            return new GridPos(cx, cy);
        }

        public Vector3 GridToWorld(GridPos pos, float extraHeight = 0f)
        {
            return new Vector3(
                transform.position.x + pos.x * tileSize,
                GetTileTopY(pos) + extraHeight,
                transform.position.z + pos.y * tileSize
            );
        }

        public bool TryActivateSealAt(GridPos pos, out TileKind sealType)
        {
            sealType = TileKind.Floor;
            for (int i = 0; i < _sealPositions.Count; i++)
            {
                if (_sealPositions[i] == pos && !_activatedSealIndices.Contains(i))
                {
                    _activatedSealIndices.Add(i);
                    sealType = _grid[pos.x, pos.y];
                    _grid[pos.x, pos.y] = TileKind.Floor;
                    RebuildSingleTileVisual(pos);
                    return true;
                }
            }
            return false;
        }

        public float GetTileTopY(GridPos pos)
        {
            if (!InBounds(pos.x, pos.y))
                return transform.position.y - 3.5f;

            TileKind kind = _grid[pos.x, pos.y];
            float elev = _elevationOffset != null ? _elevationOffset[pos.x, pos.y] : 0f;

            if (kind == TileKind.Wall)
                return transform.position.y + elev + (tileSize * 0.95f);
            if (kind == TileKind.Gap)
                return transform.position.y + elev - 0.35f;

            return transform.position.y + elev + 0.22f;
        }

        public bool TryGetTileAtObject(GameObject obj, out GridPos foundPos)
        {
            foreach (var kvp in _tileObjects)
            {
                if (kvp.Value == obj)
                {
                    foundPos = kvp.Key;
                    return true;
                }
            }
            foundPos = default;
            return false;
        }

        public void HighlightTiles(HashSet<GridPos> validMoves)
        {
            foreach (var kvp in _tileObjects)
            {
                GridPos pos = kvp.Key;
                TileKind kind = _grid[pos.x, pos.y];
                Renderer r = kvp.Value.GetComponent<Renderer>();
                if (r == null) continue;

                if (validMoves.Contains(pos))
                    r.material.color = new Color(0.20f, 0.92f, 0.96f);
                else
                    r.material.color = GetTerrainColor(pos, kind);
            }
        }

        private void BuildCandidateLayout(System.Random rng, int targetSeals)
        {
            _grid = new TileKind[width, height];
            _elevationOffset = new float[width, height];
            _sealPositions.Clear();
            _activatedSealIndices.Clear();

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    _grid[x, y] = TileKind.Floor;
                    float wave = Mathf.Sin(x * 0.85f) + Mathf.Cos(y * 0.85f);
                    int terrace = Mathf.Clamp(Mathf.RoundToInt((wave + 2f) * 0.75f), 0, 3);
                    _elevationOffset[x, y] = terrace * escherStepHeight;
                }
            }

            _startPos = new GridPos(0, rng.Next(0, height));
            _goalPos = new GridPos(width - 1, rng.Next(0, height));

            int ridgeA = width / 3;
            int ridgeB = (width * 2) / 3;
            int gapA = rng.Next(1, height - 1);
            int gapB = rng.Next(1, height - 1);

            for (int y = 0; y < height; y++)
            {
                if (y != gapA && rng.NextDouble() < 0.75)
                    _grid[ridgeA, y] = TileKind.Wall;
                if (y != gapB && rng.NextDouble() < 0.75)
                    _grid[ridgeB, y] = rng.NextDouble() < 0.5 ? TileKind.Wall : TileKind.Gap;
            }

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    GridPos pos = new GridPos(x, y);
                    if (pos == _startPos || pos == _goalPos) continue;
                    if (_grid[x, y] != TileKind.Floor) continue;

                    double roll = rng.NextDouble();
                    if (roll < wallDensity)
                        _grid[x, y] = TileKind.Wall;
                    else if (roll < wallDensity + gapDensity)
                        _grid[x, y] = TileKind.Gap;
                }
            }

            List<GridPos> openFloors = new List<GridPos>();
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                {
                    GridPos p = new GridPos(x, y);
                    if (p != _startPos && p != _goalPos && _grid[x, y] == TileKind.Floor)
                        openFloors.Add(p);
                }

            int sealsToPlace = Mathf.Min(targetSeals, openFloors.Count);
            for (int i = 0; i < sealsToPlace; i++)
            {
                int idx = rng.Next(openFloors.Count);
                GridPos sealPos = openFloors[idx];
                openFloors.RemoveAt(idx);

                _grid[sealPos.x, sealPos.y] = (i % 2 == 0) ? TileKind.SwitchRook : TileKind.SwitchBishop;
                _sealPositions.Add(sealPos);
            }

            _grid[_startPos.x, _startPos.y] = TileKind.Start;
            _grid[_goalPos.x, _goalPos.y] = TileKind.Goal;
        }

        private void BuildStructuredFallbackLayout(System.Random rng)
        {
            _grid = new TileKind[width, height];
            _elevationOffset = new float[width, height];
            _sealPositions.Clear();
            _activatedSealIndices.Clear();

            int shift = rng.Next(0, 4);
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    _grid[x, y] = TileKind.Floor;
                    _elevationOffset[x, y] = ((x + y + shift) % 3) * escherStepHeight;
                }
            }

            _startPos = new GridPos(0, 0);
            _goalPos = new GridPos(width - 1, height - 1);

            int wallX = width / 2;
            for (int y = 0; y < height; y++)
                _grid[wallX, y] = (y == height / 2) ? TileKind.Gap : TileKind.Wall;

            GridPos s1 = new GridPos(2, 2);
            GridPos s2 = new GridPos(wallX + 1, height - 2);
            _grid[s1.x, s1.y] = TileKind.SwitchRook;
            _grid[s2.x, s2.y] = TileKind.SwitchBishop;
            _sealPositions.Add(s1);
            _sealPositions.Add(s2);

            _grid[_startPos.x, _startPos.y] = TileKind.Start;
            _grid[_goalPos.x, _goalPos.y] = TileKind.Goal;
        }

        private bool IsSolvableWithSeals(int requiredMinMoves, out int bestMoves)
        {
            bestMoves = int.MaxValue;
            int allSealsMask = (1 << _sealPositions.Count) - 1;

            Queue<(GridPos pos, PieceType piece, int mask, int moves)> queue =
                new Queue<(GridPos, PieceType, int, int)>();
            HashSet<(GridPos, PieceType, int)> visited = new HashSet<(GridPos, PieceType, int)>();

            int startMask = CheckSealMaskAt(_startPos, 0);
            queue.Enqueue((_startPos, PieceType.Pawn, startMask, 0));
            visited.Add((_startPos, PieceType.Pawn, startMask));

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();

                if (current.pos == _goalPos && current.mask == allSealsMask)
                {
                    bestMoves = current.moves;
                    return bestMoves >= requiredMinMoves;
                }

                foreach (PieceType nextPiece in Enum.GetValues(typeof(PieceType)))
                {
                    if (nextPiece == current.piece) continue;
                    var switchState = (current.pos, nextPiece, current.mask);
                    if (visited.Add(switchState))
                        queue.Enqueue((current.pos, nextPiece, current.mask, current.moves));
                }

                foreach (GridPos nextPos in GetValidMoves(current.pos, current.piece))
                {
                    int nextMask = CheckSealMaskAt(nextPos, current.mask);
                    var moveState = (nextPos, current.piece, nextMask);
                    if (visited.Add(moveState))
                        queue.Enqueue((nextPos, current.piece, nextMask, current.moves + 1));
                }
            }

            return false;
        }

        private int CheckSealMaskAt(GridPos pos, int currentMask)
        {
            for (int i = 0; i < _sealPositions.Count; i++)
            {
                if (_sealPositions[i] == pos)
                    currentMask |= (1 << i);
            }
            return currentMask;
        }

        public List<GridPos> GetValidMoves(GridPos from, PieceType piece)
        {
            List<GridPos> moves = new List<GridPos>();

            switch (piece)
            {
                case PieceType.Pawn:
                    TryPawnStepOrHop(moves, from, 0, 1);
                    TryPawnStepOrHop(moves, from, 1, 0);
                    TryPawnStepOrHop(moves, from, -1, 0);
                    break;

                case PieceType.Rook:
                    // Horizontal (left/right): unstoppable until blocked or falls off the edge
                    AddUnstoppableHorizontalRookMove(moves, from, 1);
                    AddUnstoppableHorizontalRookMove(moves, from, -1);

                    // Vertical (up/down): slides until blocked by Wall or Gap
                    AddSlidingMoves(moves, from, 0, 1);
                    AddSlidingMoves(moves, from, 0, -1);
                    break;

                case PieceType.Bishop:
                    AddBishopMoves(moves, from, 1, 1);
                    AddBishopMoves(moves, from, 1, -1);
                    AddBishopMoves(moves, from, -1, 1);
                    AddBishopMoves(moves, from, -1, -1);
                    break;

                case PieceType.Knight:
                    int[,] jumps =
                    {
                        { 2, 1 }, { 2, -1 }, { -2, 1 }, { -2, -1 },
                        { 1, 2 }, { 1, -2 }, { -1, 2 }, { -1, -2 }
                    };
                    for (int i = 0; i < jumps.GetLength(0); i++)
                    {
                        int nx = from.x + jumps[i, 0];
                        int ny = from.y + jumps[i, 1];
                        if (InBounds(nx, ny) && _grid[nx, ny] != TileKind.Wall && _grid[nx, ny] != TileKind.Gap)
                            moves.Add(new GridPos(nx, ny));
                    }
                    break;
            }

            return moves;
        }

        private void AddUnstoppableHorizontalRookMove(List<GridPos> moves, GridPos from, int dx)
        {
            int cx = from.x + dx;
            int cy = from.y;
            GridPos lastSafe = from;

            while (InBounds(cx, cy))
            {
                TileKind kind = _grid[cx, cy];
                if (kind == TileKind.Wall || kind == TileKind.Gap)
                {
                    if (lastSafe != from) moves.Add(lastSafe);
                    return;
                }

                lastSafe = new GridPos(cx, cy);
                cx += dx;
            }

            // No wall before the edge: clicking the last edge tile (or edge) launches the Rook off the board
            if (lastSafe != from)
                moves.Add(lastSafe);
        }

        private void TryPawnStepOrHop(List<GridPos> moves, GridPos from, int dx, int dy)
        {
            int nx = from.x + dx;
            int ny = from.y + dy;
            if (!InBounds(nx, ny)) return;

            TileKind nextKind = _grid[nx, ny];
            if (nextKind == TileKind.Wall) return;

            if (nextKind == TileKind.Gap)
            {
                int hx = nx + dx;
                int hy = ny + dy;
                if (InBounds(hx, hy) && _grid[hx, hy] != TileKind.Wall && _grid[hx, hy] != TileKind.Gap)
                    moves.Add(new GridPos(hx, hy));
                return;
            }

            moves.Add(new GridPos(nx, ny));
        }

        private void AddSlidingMoves(List<GridPos> moves, GridPos from, int dx, int dy)
        {
            int cx = from.x + dx;
            int cy = from.y + dy;

            while (InBounds(cx, cy))
            {
                TileKind kind = _grid[cx, cy];
                if (kind == TileKind.Wall || kind == TileKind.Gap) break;

                moves.Add(new GridPos(cx, cy));
                cx += dx;
                cy += dy;
            }
        }

        private void AddBishopMoves(List<GridPos> moves, GridPos from, int dx, int dy)
        {
            int cx = from.x + dx;
            int cy = from.y + dy;
            bool phasedGap = false;

            while (InBounds(cx, cy))
            {
                TileKind kind = _grid[cx, cy];
                if (kind == TileKind.Wall) break;

                if (kind == TileKind.Gap)
                {
                    if (phasedGap) break;
                    phasedGap = true;
                    cx += dx;
                    cy += dy;
                    continue;
                }

                moves.Add(new GridPos(cx, cy));
                phasedGap = false;
                cx += dx;
                cy += dy;
            }
        }

        private bool InBounds(int x, int y) => x >= 0 && x < width && y >= 0 && y < height;

        private void SpawnEscherTerrain()
        {
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    GridPos pos = new GridPos(x, y);
                    RebuildSingleTileVisual(pos);
                }
            }
        }

        private void RebuildSingleTileVisual(GridPos pos)
        {
            if (_tileObjects.TryGetValue(pos, out GameObject existing) && existing != null)
            {
                if (Application.isPlaying) Destroy(existing);
                else DestroyImmediate(existing);
            }

            TileKind kind = _grid[pos.x, pos.y];
            float elev = _elevationOffset[pos.x, pos.y];
            float wx = transform.position.x + pos.x * tileSize;
            float wz = transform.position.z + pos.y * tileSize;

            GameObject tileObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tileObj.transform.SetParent(transform);
            tileObj.name = $"EscherTerrain_{pos.x}_{pos.y}_{kind}";

            if (kind == TileKind.Wall)
            {
                float h = tileSize * 0.95f;
                tileObj.transform.localScale = new Vector3(tileSize * 0.94f, h, tileSize * 0.94f);
                tileObj.transform.position = new Vector3(wx, transform.position.y + elev + h * 0.5f, wz);
            }
            else if (kind == TileKind.Gap)
            {
                tileObj.transform.localScale = new Vector3(tileSize * 0.35f, 0.04f, tileSize * 0.35f);
                tileObj.transform.position = new Vector3(wx, transform.position.y + elev - 0.35f, wz);
            }
            else
            {
                float h = 0.22f;
                tileObj.transform.localScale = new Vector3(tileSize * 0.94f, h, tileSize * 0.94f);
                tileObj.transform.position = new Vector3(wx, transform.position.y + elev + h * 0.5f, wz);

                if (addRuinedPillars)
                {
                    float pillarTop = transform.position.y + elev;
                    float pillarBottom = transform.position.y - 2.2f;
                    float pillarHeight = Mathf.Max(0.2f, pillarTop - pillarBottom);

                    GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pillar.name = $"RuinedPillar_{pos.x}_{pos.y}";
                    pillar.transform.SetParent(transform);
                    Destroy(pillar.GetComponent<Collider>());
                    pillar.transform.localScale = new Vector3(tileSize * 0.68f, pillarHeight, tileSize * 0.68f);
                    pillar.transform.position = new Vector3(wx, pillarBottom + pillarHeight * 0.5f, wz);
                    pillar.GetComponent<Renderer>().material.color = new Color(0.24f, 0.25f, 0.28f);
                    _decorObjects.Add(pillar);
                }
            }

            tileObj.GetComponent<Renderer>().material.color = GetTerrainColor(pos, kind);
            _tileObjects[pos] = tileObj;
        }

        private Color GetTerrainColor(GridPos pos, TileKind kind)
        {
            if (kind == TileKind.Start) return new Color(0.22f, 0.78f, 0.48f);
            if (kind == TileKind.Goal) return IsGoalUnlocked ? new Color(0.98f, 0.76f, 0.20f) : new Color(0.55f, 0.48f, 0.25f);
            if (kind == TileKind.Wall) return new Color(0.22f, 0.23f, 0.29f);
            if (kind == TileKind.Gap) return new Color(0.05f, 0.05f, 0.08f);
            if (kind == TileKind.SwitchRook) return new Color(0.88f, 0.32f, 0.28f);
            if (kind == TileKind.SwitchBishop) return new Color(0.32f, 0.60f, 0.96f);

            float elev = _elevationOffset != null ? _elevationOffset[pos.x, pos.y] : 0f;
            float mossMix = Mathf.Clamp01(elev / Mathf.Max(0.01f, escherStepHeight * 3f));
            Color weatheredStone = new Color(0.58f, 0.57f, 0.54f);
            Color mossyLedge = new Color(0.42f, 0.52f, 0.43f);
            return Color.Lerp(weatheredStone, mossyLedge, mossMix);
        }

        private void ClearSpawnedObjects()
        {
            foreach (var kvp in _tileObjects)
            {
                if (kvp.Value != null)
                {
                    if (Application.isPlaying) Destroy(kvp.Value);
                    else DestroyImmediate(kvp.Value);
                }
            }
            _tileObjects.Clear();

            for (int i = 0; i < _decorObjects.Count; i++)
            {
                if (_decorObjects[i] != null)
                {
                    if (Application.isPlaying) Destroy(_decorObjects[i]);
                    else DestroyImmediate(_decorObjects[i]);
                }
            }
            _decorObjects.Clear();
        }
    }
}