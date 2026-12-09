using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Rulebreakers.PuzzleGen
{
    public class RulebreakerPlayerController : MonoBehaviour
    {
        public ChessPuzzleGenerator puzzleGenerator;
        public float slideSpeed = 10f;
        public float knightJumpDuration = 0.28f;
        public float knightJumpArcHeight = 1.15f;

        private GridPos _currentPos;
        private PieceType _activePiece = PieceType.Pawn;
        private int _transformationCount = 0;
        private int _moveCount = 0;
        private HashSet<GridPos> _validMoves = new HashSet<GridPos>();
        private Vector3 _targetWorldPos;
        private GameObject _pieceRoot;
        private GameObject _visualBody;
        private bool _goalReached = false;
        private bool _isAnimatingMove = false;
        private string _lastAbilityNote = "Pawn: Walk or 1-tile gap hop (No wall jump)";

        private void OnEnable()
        {
            if (puzzleGenerator != null)
                puzzleGenerator.OnPuzzleGenerated += ResetToStart;
        }

        private void OnDisable()
        {
            if (puzzleGenerator != null)
                puzzleGenerator.OnPuzzleGenerated -= ResetToStart;
        }

        private void Start()
        {
            BuildPieceObject();
            if (puzzleGenerator != null)
                ResetToStart();
        }

        private void Update()
        {
            if (puzzleGenerator == null || _pieceRoot == null) return;

            if (!_isAnimatingMove)
            {
                _pieceRoot.transform.position = Vector3.Lerp(_pieceRoot.transform.position, _targetWorldPos, Time.deltaTime * slideSpeed);

                if (Input.GetKeyDown(KeyCode.Alpha1)) SwitchPiece(PieceType.Pawn);
                if (Input.GetKeyDown(KeyCode.Alpha2)) SwitchPiece(PieceType.Rook);
                if (Input.GetKeyDown(KeyCode.Alpha3)) SwitchPiece(PieceType.Knight);
                if (Input.GetKeyDown(KeyCode.Alpha4)) SwitchPiece(PieceType.Bishop);

                if (Input.GetKeyDown(KeyCode.R))
                {
                    puzzleGenerator.GeneratePuzzle();
                }

                if (Input.GetMouseButtonDown(0))
                {
                    Camera rayCam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
                    if (rayCam != null)
                    {
                        Ray ray = rayCam.ScreenPointToRay(Input.mousePosition);
                        if (Physics.Raycast(ray, out RaycastHit hit))
                        {
                            if (puzzleGenerator.TryGetTileAtObject(hit.collider.gameObject, out GridPos clickedPos))
                            {
                                if (_validMoves.Contains(clickedPos))
                                {
                                    StartCoroutine(MoveToRoutine(clickedPos));
                                }
                            }
                        }
                    }
                }
            }
        }

        public void ResetToStart()
        {
            if (puzzleGenerator == null || _pieceRoot == null) return;

            StopAllCoroutines();
            _isAnimatingMove = false;
            _goalReached = false;
            _moveCount = 0;
            _activePiece = PieceType.Pawn;
            _currentPos = puzzleGenerator.StartPos;
            _targetWorldPos = puzzleGenerator.GridToWorld(_currentPos, 0.35f);
            _pieceRoot.transform.position = _targetWorldPos;
            UpdateAbilityNote();
            UpdateVisualShape();
            RefreshValidMoves();
        }

        private void SwitchPiece(PieceType nextPiece)
        {
            if (_activePiece == nextPiece) return;

            int cost = (nextPiece == PieceType.Knight) ? 2 : 1;
            _transformationCount += cost;
            _activePiece = nextPiece;

            UpdateAbilityNote();
            UpdateVisualShape();
            RefreshValidMoves();
        }

        private void UpdateAbilityNote()
        {
            _lastAbilityNote = _activePiece switch
            {
                PieceType.Pawn => "Pawn Bonus: 1-tile gap hop | Weakness: No wall jump",
                PieceType.Rook => "Rook: Unstoppable horizontal slide (falls off if no wall!) | Weakness: Blocked by gaps",
                PieceType.Knight => "Knight Bonus: 2+1 L-leap over walls/gaps | Weakness: +2 cost, no short steps",
                PieceType.Bishop => "Bishop Bonus: Phases 1 gap diagonally | Weakness: Diagonal only",
                _ => ""
            };
        }

        private IEnumerator MoveToRoutine(GridPos clickedPos)
        {
            _isAnimatingMove = true;

            int dx = clickedPos.x - _currentPos.x;
            int dy = clickedPos.y - _currentPos.y;
            bool isHorizontalRookMove = (_activePiece == PieceType.Rook && dx != 0 && dy == 0);

            GridPos resolvedTarget = clickedPos;
            bool fellOffEdge = false;

            if (isHorizontalRookMove)
            {
                int dirX = dx > 0 ? 1 : -1;
                resolvedTarget = puzzleGenerator.ResolveHorizontalRookSlide(_currentPos, dirX, out fellOffEdge);
            }

            Vector3 startPos = _pieceRoot.transform.position;
            Vector3 endPos = puzzleGenerator.GridToWorld(resolvedTarget, 0.35f);

            bool isPawnGapHop = (_activePiece == PieceType.Pawn && (Mathf.Abs(dx) == 2 || Mathf.Abs(dy) == 2));

            if (_activePiece == PieceType.Knight)
            {
                Vector3 midPoint = Vector3.Lerp(startPos, endPos, 0.66f) + Vector3.up * knightJumpArcHeight;
                float elapsed = 0f;

                while (elapsed < knightJumpDuration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / knightJumpDuration);

                    Vector3 p1 = Vector3.Lerp(startPos, midPoint, Mathf.Min(t / 0.65f, 1f));
                    Vector3 p2 = Vector3.Lerp(midPoint, endPos, Mathf.Max((t - 0.65f) / 0.35f, 0f));
                    _pieceRoot.transform.position = Vector3.Lerp(p1, p2, t);
                    yield return null;
                }
            }
            else if (isPawnGapHop)
            {
                float elapsed = 0f;
                float duration = 0.20f;
                while (elapsed < duration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    float hopArc = Mathf.Sin(t * Mathf.PI) * 0.55f;
                    _pieceRoot.transform.position = Vector3.Lerp(startPos, endPos, t) + Vector3.up * hopArc;
                    yield return null;
                }
            }
            else
            {
                float elapsed = 0f;
                float duration = isHorizontalRookMove ? 0.22f : 0.16f;
                while (elapsed < duration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    _pieceRoot.transform.position = Vector3.Lerp(startPos, endPos, t);
                    yield return null;
                }
            }

            if (fellOffEdge)
            {
                // Animate falling into the abyss and return to StartPos
                Vector3 fallEnd = endPos + Vector3.down * 3.5f;
                float fallElapsed = 0f;
                float fallDuration = 0.35f;
                while (fallElapsed < fallDuration)
                {
                    fallElapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(fallElapsed / fallDuration);
                    _pieceRoot.transform.position = Vector3.Lerp(endPos, fallEnd, t);
                    yield return null;
                }

                _currentPos = puzzleGenerator.StartPos;
                _targetWorldPos = puzzleGenerator.GridToWorld(_currentPos, 0.35f);
                _pieceRoot.transform.position = _targetWorldPos;
                _transformationCount++;
                _moveCount++;
                _lastAbilityNote = "Rook slid off the edge with no wall to stop it! Returned to Start (+1 drift).";
                _isAnimatingMove = false;
                UpdateVisualShape();
                RefreshValidMoves();
                yield break;
            }

            _currentPos = resolvedTarget;
            _moveCount++;
            endPos = puzzleGenerator.GridToWorld(_currentPos, 0.35f);
            _targetWorldPos = endPos;
            _pieceRoot.transform.position = _targetWorldPos;
            _isAnimatingMove = false;

            if (puzzleGenerator.TryActivateSealAt(_currentPos, out TileKind sealKind))
            {
                _lastAbilityNote = $"Collected {sealKind} Seal ({puzzleGenerator.ActivatedSeals}/{puzzleGenerator.TotalSeals})!";
            }

            TileKind landedKind = puzzleGenerator.GetTileKind(_currentPos);
            if (landedKind == TileKind.Goal && !_goalReached)
            {
                if (puzzleGenerator.IsGoalUnlocked)
                {
                    _goalReached = true;
                    Debug.Log($"[Rulebreakers] Tough Puzzle Solved in {_moveCount} moves! Transformations: {_transformationCount}.");
                }
                else
                {
                    _lastAbilityNote = $"Goal locked! Collect all seals ({puzzleGenerator.ActivatedSeals}/{puzzleGenerator.TotalSeals}) first.";
                }
            }

            RefreshValidMoves();
        }

        private void RefreshValidMoves()
        {
            _validMoves = new HashSet<GridPos>(puzzleGenerator.GetValidMoves(_currentPos, _activePiece));
            puzzleGenerator.HighlightTiles(_validMoves);
        }

        private void BuildPieceObject()
        {
            if (_pieceRoot != null) return;

            _pieceRoot = new GameObject("RulebreakerPiece");
            _visualBody = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            _visualBody.name = "PieceVisual";
            _visualBody.transform.SetParent(_pieceRoot.transform);
            _visualBody.transform.localPosition = Vector3.zero;
            Destroy(_visualBody.GetComponent<Collider>());
        }

        private void UpdateVisualShape()
        {
            if (_visualBody == null) return;

            Vector3 baseScale = _activePiece switch
            {
                PieceType.Pawn => new Vector3(0.36f, 0.32f, 0.36f),
                PieceType.Rook => new Vector3(0.56f, 0.48f, 0.56f),
                PieceType.Knight => new Vector3(0.45f, 0.54f, 0.45f),
                PieceType.Bishop => new Vector3(0.40f, 0.62f, 0.40f),
                _ => Vector3.one * 0.4f
            };

            float drift = Mathf.Clamp(_transformationCount * 0.02f, 0f, 0.30f);
            _visualBody.transform.localScale = baseScale + new Vector3(-drift * 0.15f, drift, -drift * 0.15f);

            Color formColor = _activePiece switch
            {
                PieceType.Pawn => Color.white,
                PieceType.Rook => new Color(0.95f, 0.42f, 0.38f),
                PieceType.Knight => new Color(0.42f, 0.90f, 0.58f),
                PieceType.Bishop => new Color(0.48f, 0.68f, 1.0f),
                _ => Color.white
            };

            Color driftTint = new Color(0.75f, 0.35f, 0.95f);
            float driftBlend = Mathf.Clamp01(_transformationCount / 15f);
            _visualBody.GetComponent<Renderer>().material.color = Color.Lerp(formColor, driftTint, driftBlend);
        }

        private void OnGUI()
        {
            GUIStyle style = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                alignment = TextAnchor.UpperLeft
            };

            string goalStatus = puzzleGenerator != null && puzzleGenerator.IsGoalUnlocked
                ? "GOAL UNLOCKED!"
                : $"Seals: {(puzzleGenerator != null ? puzzleGenerator.ActivatedSeals : 0)}/{(puzzleGenerator != null ? puzzleGenerator.TotalSeals : 0)}";

            string status = _goalReached
                ? "PUZZLE SOLVED! Press [R] for next room"
                : $"{goalStatus} | Click CYAN tile";

            GUI.Box(
                new Rect(16, 16, 540, 122),
                $"Form: {_activePiece}  |  Moves: {_moveCount}  |  Identity Drift: {_transformationCount}\n" +
                "[1] Pawn   [2] Rook   [3] Knight (+2 Drift)   [4] Bishop   |   [R] New Room\n" +
                $"{_lastAbilityNote}\n" +
                status,
                style
            );
        }
    }
}