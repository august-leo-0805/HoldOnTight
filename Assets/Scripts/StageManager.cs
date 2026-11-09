using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public class StageManager : MonoBehaviour
{
    public static StageManager Instance { get; private set; }

    [Header("Gimmick Toggles")]
    public bool sealIBlock = false;
    public bool variableDropSpeed = false;
    public bool isTimeAttack = false;
    public bool infectedBlock = false;
    public bool earthquake = false;
    public bool disableHardDrop = false;

    [Header("Stage Rules")]
    public int targetLines = 40;
    public float timeAttackLimit = 60f;

    [Header("Gimmick Settings")]
    public float minDropDelay = 0.15f;
    public float maxDropDelay = 0.8f;
    public float infectionInterval = 6f;
    public Tile infectedTile;
    public Tile purifyingTile;
    public float earthquakeInterval = 10f;

    [Header("Stage Status")]
    public float stageTimer { get; private set; }
    public int clearedLines { get; private set; }
    public bool isStageCleared { get; private set; }

    [Header("Active Random Gimmicks (Debug View)")]
    public List<GimmickType> activeGimmicks = new List<GimmickType>();

    float infectionTimer;
    float earthquakeTimer;
    Vector3 originalCameraPos;
    Camera mainCamera;

    // 감염 블록 좌표 탐색용 버퍼 (GC Alloc 예방)
    readonly List<Vector3Int> occupiedPositionsBuffer = new List<Vector3Int>(200);

    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
        }
    }

    void Start()
    {
        mainCamera = Camera.main;
        if (mainCamera != null)
        {
            originalCameraPos = mainCamera.transform.position;
        }
    }

    public void ApplyStageData(StageData data)
    {
        sealIBlock = data.sealIBlock;
        variableDropSpeed = data.variableDropSpeed;
        isTimeAttack = data.isTimeAttack;
        infectedBlock = data.infectedBlock;
        earthquake = data.earthquake;
        disableHardDrop = data.disableHardDrop;

        targetLines = data.targetLines;
        timeAttackLimit = data.timeAttackLimit;

        minDropDelay = data.minDropDelay;
        maxDropDelay = data.maxDropDelay;
        infectionInterval = data.infectionInterval;
        infectedTile = data.infectedTile;
        earthquakeInterval = data.earthquakeInterval;

        activeGimmicks.Clear();
        if (sealIBlock) activeGimmicks.Add(GimmickType.SealIBlock);
        if (variableDropSpeed) activeGimmicks.Add(GimmickType.VariableDropSpeed);
        if (isTimeAttack) activeGimmicks.Add(GimmickType.TimeAttack);
        if (infectedBlock) activeGimmicks.Add(GimmickType.InfectedBlock);
        if (earthquake) activeGimmicks.Add(GimmickType.Earthquake);
        if (disableHardDrop) activeGimmicks.Add(GimmickType.DisableHardDrop);

        UIManager.Instance.UpdateStageIcon(data.stageIcon);
        UIManager.Instance.UpdateActiveGimmickIcons(activeGimmicks);

        ResetStage();
    }

    public void ApplyRandomModeData(ModeData modeData)
    {
        ResetAllGimmickFlags();
        activeGimmicks.Clear();

        targetLines = modeData.targetLines;
        timeAttackLimit = modeData.timeAttackLimit;
        minDropDelay = modeData.minDropDelay;
        maxDropDelay = modeData.maxDropDelay;
        infectionInterval = modeData.infectionInterval;
        earthquakeInterval = modeData.earthquakeInterval;

        List<GimmickType> pool = new List<GimmickType>(modeData.gimmickPool);
        int pickCount = Mathf.Min(modeData.randomGimmickCount, pool.Count);

        for (int i = 0; i < pickCount; i++)
        {
            int randIndex = Random.Range(i, pool.Count);
            GimmickType selected = pool[randIndex];
            pool[randIndex] = pool[i];
            pool[i] = selected;

            activeGimmicks.Add(selected);
            EnableGimmickFlag(selected);
        }

        UIManager.Instance.UpdateActiveGimmickIcons(activeGimmicks);
        Debug.Log($"[{modeData.modeTitle}] 적용된 랜덤 기믹: {string.Join(", ", activeGimmicks)}");
    }

    void ResetAllGimmickFlags()
    {
        sealIBlock = false;
        variableDropSpeed = false;
        isTimeAttack = false;
        infectedBlock = false;
        earthquake = false;
        disableHardDrop = false;
    }

    void EnableGimmickFlag(GimmickType type)
    {
        switch (type)
        {
            case GimmickType.SealIBlock: sealIBlock = true; break;
            case GimmickType.VariableDropSpeed: variableDropSpeed = true; break;
            case GimmickType.TimeAttack: isTimeAttack = true; break;
            case GimmickType.InfectedBlock: infectedBlock = true; break;
            case GimmickType.Earthquake: earthquake = true; break;
            case GimmickType.DisableHardDrop: disableHardDrop = true; break;
        }
    }
    public void ResetStage()
    {
        clearedLines = 0;
        isStageCleared = false;
        infectionTimer = 0f;
        earthquakeTimer = 0f;

        stageTimer = isTimeAttack ? timeAttackLimit : 0f;
    }

    void Update()
    {
        if (isStageCleared || GameManager.Instance.isGameOver) return;

        UpdateTimer();
        HandleVariableDropSpeed();
        HandleInfection();
        HandleEarthquake();
    }

    #region Timer & Line Clear Logic
    void UpdateTimer()
    {
        if (isTimeAttack)
        {
            stageTimer -= Time.deltaTime;
            if (stageTimer <= 0f)
            {
                stageTimer = 0f;
                GameManager.Instance.GameOver();
            }
        }
        else
        {
            stageTimer += Time.deltaTime;
        }

        UIManager.Instance.UpdateTimerUI(stageTimer, isTimeAttack);
    }

    public void AddClearedLines(int count)
    {
        clearedLines += count;
        UIManager.Instance.UpdateLinesUI(clearedLines, targetLines);

        if (clearedLines >= targetLines)
        {
            StageClear();
        }
    }

    void StageClear()
    {
        isStageCleared = true;
        Time.timeScale = 0f;
        UIManager.Instance.ShowStageClear();
    }
    #endregion

    #region Gimmick Logic
    void HandleVariableDropSpeed()
    {
        if (!variableDropSpeed) return;

        Piece piece = GameManager.Instance.piece;
        if (piece == null) return;

        float t = Mathf.PingPong(Time.time * 0.5f, 1f);
        piece.stepDelay = Mathf.Lerp(minDropDelay, maxDropDelay, t);
    }

    void HandleInfection()
    {
        if (!infectedBlock) return;

        infectionTimer += Time.deltaTime;
        if (infectionTimer >= infectionInterval)
        {
            infectionTimer = 0f;
            SpreadInfection();
        }
    }

    void SpreadInfection()
    {
        Board board = GameManager.Instance.board;
        if (board == null || infectedTile == null) return;

        RectInt bounds = board.Bounds;
        occupiedPositionsBuffer.Clear();

        for (int x = bounds.xMin; x < bounds.xMax; x++)
        {
            for (int y = bounds.yMin; y < bounds.yMax; y++)
            {
                Vector3Int pos = new Vector3Int(x, y, 0);
                TileBase tile = board.tilemap.GetTile(pos);

                // 타일이 존재하고, 이미 오염되었거나 정화 중인 타일은 제외
                if (tile != null && tile != infectedTile && tile != purifyingTile)
                {
                    occupiedPositionsBuffer.Add(pos);
                }
            }
        }

        if (occupiedPositionsBuffer.Count > 0)
        {
            Vector3Int targetPos = occupiedPositionsBuffer[Random.Range(0, occupiedPositionsBuffer.Count)];
            board.tilemap.SetTile(targetPos, infectedTile);
        }
    }
    void HandleEarthquake()
    {
        if (!earthquake) return;

        earthquakeTimer += Time.deltaTime;
        if (earthquakeTimer >= earthquakeInterval)
        {
            earthquakeTimer = 0f;
            StartCoroutine(EarthquakeRoutine());
        }
    }

    IEnumerator EarthquakeRoutine()
    {
        float duration = 0.5f;
        float elapsed = 0f;

        if (mainCamera == null) mainCamera = Camera.main;

        while (elapsed < duration)
        {
            if (mainCamera != null)
            {
                Vector3 randomOffset = (Vector3)Random.insideUnitCircle * 0.2f;
                mainCamera.transform.position = originalCameraPos + randomOffset;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (mainCamera != null)
        {
            mainCamera.transform.position = originalCameraPos;
        }

        ShiftBoardRows();
    }

    void ShiftBoardRows()
    {
        Board board = GameManager.Instance.board;
        if (board == null) return;

        RectInt bounds = board.Bounds;
        int randomRow = Random.Range(bounds.yMin, bounds.yMin + 5);
        int shiftDir = Random.value > 0.5f ? 1 : -1;

        TileBase[] tempRow = new TileBase[bounds.width];

        for (int x = bounds.xMin; x < bounds.xMax; x++)
        {
            tempRow[x - bounds.xMin] = board.tilemap.GetTile(new Vector3Int(x, randomRow, 0));
        }

        for (int x = bounds.xMin; x < bounds.xMax; x++)
        {
            int newX = x + shiftDir;
            if (newX >= bounds.xMin && newX < bounds.xMax)
            {
                board.tilemap.SetTile(new Vector3Int(newX, randomRow, 0), tempRow[x - bounds.xMin]);
            }
        }
    }
    #endregion
}