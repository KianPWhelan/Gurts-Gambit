using UnityEngine;

[CreateAssetMenu(fileName = "CardLibrary", menuName = "Scriptable Objects/CardLibrary")]
public class CardLibrary : ScriptableObject
{
    //Player
    public Texture2D crouchCard;
    public Texture2D dashCard;
    public Texture2D diveCard;
    public Texture2D doubleJumpCard;
    public Texture2D sprintCard;
    public Texture2D wallRunCard;

    //Gurt
    public Texture2D spitGurtCard;
    public Texture2D cloneGurtCard;
    public Texture2D speedGurtCard;
    public Texture2D jumpDistanceGurtCard;
}
