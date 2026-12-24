using TMPro;
using UnityEngine;

public class BudgetRecordDisplay : MonoBehaviour
{
    [SerializeField] private TMP_Text recordText;
    [SerializeField] private string prefix = "Рекорд: ";

    private void OnEnable()
    {
        Refresh();
    }

    public void Refresh()
    {
        if (recordText == null)
            return;

        int record = PlayerPrefs.GetInt(
            BudgetRecordSaver.RecordKey, 0
        );

        recordText.text = prefix + record;
    }
}