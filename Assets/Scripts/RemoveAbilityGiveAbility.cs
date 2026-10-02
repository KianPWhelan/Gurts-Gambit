using System;
using System.Text;
using UnityEngine;


public class RemoveAbilityGiveAbility : MonoBehaviour
{
   
   private Collider other;
   
   //Enter A Trigger to gain an ability.
   private void OnTriggerEnter(Collider other)
   {
      PlayerMovement movement = other.GetComponent<PlayerMovement>();
      if (movement == null)
      {
         movement = other.GetComponentInParent<PlayerMovement>();
      }

      if (movement.unlockedJump)
      {
         movement.JumpCount++;
      }
      else
      {
         movement.unlockedJump = true;
      }

      Destroy(transform.gameObject);

   }
}
