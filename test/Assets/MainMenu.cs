using UnityEngine;
using TMPro;
using Hank.Core.Systems;

public class MainMenu : MonoBehaviour
{
    private const int ContinueIndex = 0;
    private const int NewGameIndex = 1;

    [SerializeField]
    private TextMeshProUGUI _continueText;
    [SerializeField, Tooltip("Label for the New Game option (this used to be the Reset option)")]
    private TextMeshProUGUI _resetText;

    [Header("Settings")]
    [SerializeField, Tooltip("Seconds of ignored input after the menu appears, so a held key doesn't pick an option")]
    private float _inputDelay = 0.2f;
    [SerializeField]
    private string _newGameLabel = "NEW GAME";
    [SerializeField]
    private string _confirmOverwriteLabel = "OVERWRITE SAVE?";

    [Header("Colors")]
    [SerializeField]
    private Color _selectedColor = Color.yellow;
    [SerializeField]
    private Color _unselectedColor = Color.gray;
    [SerializeField]
    private Color _disabledColor = new Color(0.3f, 0.3f, 0.3f);

    private int index = NewGameIndex;
    private bool hasSave;
    private bool confirmingOverwrite;
    private float inputTimer;

    private void Start()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError($"[{nameof(MainMenu)}] No GameManager found. Start the game from the Bootstrap scene (or turn on Tools > Hank > Always Start From Bootstrap).");
            enabled = false;
            return;
        }

        GameManager.Instance.EnterMainMenu();

        hasSave = SaveManager.DoesSaveFileExist();
        index = hasSave ? ContinueIndex : NewGameIndex;
        _resetText.text = _newGameLabel;

        UpdateSelected();
    }

    private void Update()
    {
        if (inputTimer < _inputDelay)
        {
            inputTimer += Time.unscaledDeltaTime;
            return;
        }

        if (IsBusy()) return;

        GetInput();

        if (Input.GetKeyDown(KeyCode.Z))
        {
            Confirm();
        }

        UpdateSelected();
    }

    // Ignore input while a scene transition runs or after an option was picked
    private bool IsBusy()
    {
        if (GameManager.Instance.GameState != GameManager.EGameState.MainMenu) return true;
        return SceneLoader.instance != null && SceneLoader.instance.isTransitioning;
    }

    private void GetInput()
    {
        bool moved = Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.LeftArrow);

        // Continue can't be selected without a save, so there's nothing to move between
        if (moved && hasSave)
        {
            index = index == ContinueIndex ? NewGameIndex : ContinueIndex;
        }

        if (moved || Input.GetKeyDown(KeyCode.X))
        {
            CancelOverwrite();
        }
    }

    private void Confirm()
    {
        if (index == ContinueIndex)
        {
            if (!GameManager.Instance.ContinueGame())
            {
                // The save is missing or unreadable: refresh so the menu reflects that
                hasSave = SaveManager.DoesSaveFileExist();
                if (!hasSave) index = NewGameIndex;
            }
            return;
        }

        // Starting a new game deletes the save, so ask first
        if (hasSave && !confirmingOverwrite)
        {
            confirmingOverwrite = true;
            _resetText.text = _confirmOverwriteLabel;
            return;
        }

        CancelOverwrite();
        GameManager.Instance.NewGame();
    }

    private void CancelOverwrite()
    {
        if (!confirmingOverwrite) return;

        confirmingOverwrite = false;
        _resetText.text = _newGameLabel;
    }

    private void UpdateSelected()
    {
        if (!hasSave) _continueText.color = _disabledColor;
        else _continueText.color = index == ContinueIndex ? _selectedColor : _unselectedColor;

        _resetText.color = index == NewGameIndex ? _selectedColor : _unselectedColor;
    }
}
