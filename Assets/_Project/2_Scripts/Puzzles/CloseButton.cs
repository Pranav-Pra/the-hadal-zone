using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;

public class CloseButton : MonoBehaviour
{
    public void SetButton(float x, float y)
    {
        gameObject.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, y);
    }
}
