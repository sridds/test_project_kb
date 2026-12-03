using DG.Tweening;
using TriInspector;
using UnityEngine;
using UnityEngine.UI;

[DeclareFoldoutGroup("UnitSelectorMovement", Title = "Unit Selector Movement")]
[DeclareFoldoutGroup("ActionSelectionUI", Title = "Action Selection UI")]
public class BattleUIManager : MonoBehaviour
{
    public static BattleUIManager instance;

    #region -Unit Selector-

    [Group("UnitSelectorMovement")]
    [SerializeField] private GameObject unitSelectorParent;
    [SerializeField] private GameObject unitSelectorTL;
    [SerializeField] private GameObject unitSelectorTR;
    [SerializeField] private GameObject unitSelectorBL;
    [SerializeField] private GameObject unitSelectorBR;


    [Group("UnitSelectorMovement")]
    [SerializeField] private float unitSelectorMoveDuration;

    Tween unitSelectorMovementTween;

    #endregion

    #region -Action Selection UI-
    [Group("ActionSelectionUI")]
    [SerializeField] Image actionTypeSelectionBackground;
    [Group("ActionSelectionUI")]
    [SerializeField] Image attackButton;
    [Group("ActionSelectionUI")]
    [SerializeField] Image abilityButton;
    [Group("ActionSelectionUI")]
    [SerializeField] Image guardButton;
    [Group("ActionSelectionUI")]
    [SerializeField] Image itemButton;


    #endregion

    private void Awake()
    {
        Init();
    }

    void Init()
    {
        if (instance == null)
        {
            instance = this;
        }
        else
        {
            Destroy(this);
        }
    }

    public void MoveUnitSelector(Vector2 targetPosition)
    {
        if (unitSelectorMovementTween != null)
        {
            unitSelectorMovementTween.Complete();
        }
        unitSelectorMovementTween = unitSelectorParent.transform.DOMove(targetPosition, unitSelectorMoveDuration);
    }

    public void ResizeUnitSelector(Vector2 targetSize)
    {
        unitSelectorTL.transform.DOComplete();
        unitSelectorTL.transform.DOLocalMove(new Vector2(-targetSize.x, targetSize.y), unitSelectorMoveDuration);
        unitSelectorTL.transform.DOComplete();
        unitSelectorTR.transform.DOLocalMove(new Vector2(targetSize.x, targetSize.y), unitSelectorMoveDuration);
        unitSelectorTL.transform.DOComplete();
        unitSelectorBL.transform.DOLocalMove(new Vector2(-targetSize.x, -targetSize.y), unitSelectorMoveDuration);
        unitSelectorTL.transform.DOComplete();
        unitSelectorBR.transform.DOLocalMove(new Vector2(targetSize.x, -targetSize.y), unitSelectorMoveDuration);
    }

    public void SetCurrentBattleUIToUnit(PartyDataObject theUnit)
    {
        if (theUnit == null)
        {
            actionTypeSelectionBackground.color = Color.gray;
            return;
        }

        actionTypeSelectionBackground.color = theUnit.UIColor;
    }

}
