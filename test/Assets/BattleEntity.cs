using TriInspector;
using UnityEngine;


[DeclareFoldoutGroup("SelectionSettings", Title = "Selection Settings")]
public class BattleEntity : MonoBehaviour
{
    [SerializeField] protected Unit unit;

    #region -Selector Variables-
    [Group("SelectionSettings")]
    [SerializeField] public Vector2 selectorSize;
    [Group("SelectionSettings")]
    [SerializeField] public Vector2 selectorCenter;
    #endregion

    #region -Accessors-
    public Unit Unit { get { return unit; } }

    #endregion

    //When instatianted, must be initted
    public virtual void Init(Unit unit)
    {
        this.unit = unit;
    }

    public void TakeDamage(int amount)
    {
        unit.Health.TakeDamage(amount);
    }

    public void HealDamage(int amount)
    {
        unit.Health.Heal(amount);
    }
}
