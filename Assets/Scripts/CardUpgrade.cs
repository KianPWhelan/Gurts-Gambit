using System.Collections;
using System.Collections.Generic;
using Unity.VectorGraphics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

public class CardUpgrade : MonoBehaviour
{
    private BoxCollider boxCollider;

    private Collider other;

    public int randomAbility;
    
    public int setRandomAbility;

    public Camera camera;

    private PlayerMovement movement;

    private GameObject parent;

    private Animator animator;
    private Animator gurtAnimator;
    private Animator siblingAnimator;

    private GameObject gurt;

    public GameObject GurtGrabCard;
    private void Start()
    {

        camera = Camera.main;
        randomAbility = Random.Range(1, 4);
        //setRandomAbility = 3;
        
        //randomAbility = setRandomAbility;
        
        parent = transform.parent.gameObject;
        
        GurtGrabCard = GameObject.Find("GurtCardGrab");
        gurt = null;
    }

    void Update()
    {
        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            Ray ray = camera.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit))
            {
                if (hit.collider.gameObject == this.gameObject || hit.transform.IsChildOf(transform))
                {
                    
                    movement = FindAnyObjectByType<PlayerMovement>();
                    
                    
                    foreach (Transform child in parent.transform)
                    {
                        BoxCollider box = child.GetComponent<BoxCollider>();
                        if (box == null)
                        {
                            box = child.GetComponentInParent<BoxCollider>();
                        }
                        if (box)
                        {
                            box.enabled = false;
                        }
                    }
                    
                    
                    if (randomAbility == 1)
                    {
                        movement.sprintSpeed += 0.2f;
                        Debug.Log("Sprint Speed Increased!");
                    }
                    
                    if (randomAbility == 2)
                    {
                        movement.crouchSpeed += 0.2f;
                        Debug.Log("Crouched Walking Speed Increased!");
                    }
                    
                    //Jump is easiest to test
                    if (randomAbility == 3)
                    {
                        if (movement.jumpForce < 13)
                        {
                            movement.jumpForce += 0.2f;
                            Debug.Log("Jump Force Increased!");
                        }
                        else
                        {
                            movement.JumpCount++;
                            Debug.Log("Double Jump Unlocked!");
                        }
                    }
                    
                    List<Transform> siblings = new List<Transform>();

                    int numSiblings = 0;

                    foreach (Transform child in parent.transform)
                    {
                        if (child != this.transform)
                        {
                            siblings.Add(child);
                            numSiblings++;
                        }
                    }
        
                    int random = Random.Range(0, numSiblings);
        
                    Debug.Log(siblings[random]);
                    
                    if (this.TryGetComponent<Animator>(out animator))
                    {
                        animator.SetTrigger("selected");
                    }

                    //Should always be true, but just to make sure it only does this once
                    if (gurt == null)
                    {
                        GameObject gurt = Instantiate(GurtGrabCard, this.transform.position, this.transform.rotation);
                        gurt.transform.position = siblings[random].transform.position + new Vector3(0f, 0f, 0.333f);
                        
                        GameObject sibling = siblings[random].gameObject;
                    
                        StartCoroutine(animateCardRisingThenDestroy(gurt, sibling));
                    
                        //Get Gurt's and Card's Animators, then trigger them. Hopefully it lines up
                        siblings[random].TryGetComponent<Animator>(out siblingAnimator);
                        gurt.TryGetComponent<Animator>(out gurtAnimator);
                    
                        gurtAnimator.SetTrigger("GrabCard");
                        siblingAnimator.SetTrigger("CardGrabbed");
                        
                    }
                }
            }
        }
    } 

    IEnumerator animateCardRisingThenDestroy(GameObject gurt, GameObject sibling)
    {
        float time = 0f;
        Vector3 startPos = this.transform.position;
        Vector3 endPos = transform.position + (new Vector3(0, 7, 0));
        float endTime = 3f;

        yield return new WaitForSeconds(2f);
        while (time < endTime) 
        {

            if (time >= 2.8)
            {
                Destroy(gurt);
                Destroy(sibling);
            }
            time += Time.deltaTime;
            float percentageComplete = time / endTime;

            float easedPercentage = Mathf.SmoothStep(-1f, 3f, percentageComplete);
            this.transform.position = Vector3.Lerp(startPos, endPos , easedPercentage);
            yield return null;
        } 
        
        yield return new WaitForSeconds(3f);
        
        SceneManager.LoadScene("FirstSceneCopy");
        
        //Destroy(gameObject);
    }
    
}
