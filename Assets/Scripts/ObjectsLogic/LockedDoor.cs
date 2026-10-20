using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.VisualScripting;
using UnityEngine;

public class LockedDoor : MonoBehaviour
{
    [SerializeField] GameObject[] keysRequired;
    private List<TextMeshPro> doorTextList = new List<TextMeshPro>();

    private void Start()
    {
        foreach (TextMeshPro text in GetComponentsInChildren<TextMeshPro>())
        {
            doorTextList.Add(text);
            text.enabled = false;
            
        }
        Debug.Log(doorTextList.Count);
    }

    private void showText(int keyCount)
    {
        foreach (TextMeshPro text in doorTextList) 
        {
            text.enabled = true;
            text.text = keyCount + " more keys needed";
        }
        StartCoroutine(HideText());
    }

    IEnumerator HideText()
    {
        yield return new WaitForSeconds(4f);
        foreach(TextMeshPro text in doorTextList) { text.enabled = false; }
    }

    private void OnTriggerEnter(Collider other)
    {
        int count = 0;
        if (other.tag == "Player")
        {

            for (int i = 0; i < keysRequired.Length; i++) 
            {
                if (keysRequired[i] == null) 
                {
                    count++;
                }
                   
            }
        }
        if (count >= keysRequired.Length)
            Destroy(gameObject);
        else
        {
            showText(keysRequired.Length - count);
        }
    }
}
