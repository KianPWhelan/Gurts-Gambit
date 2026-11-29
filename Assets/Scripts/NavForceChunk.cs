using UnityEngine;
using Unity.AI.Navigation;

[RequireComponent(typeof(NavMeshSurface))]
public class RuntimeNavMeshBuilder : MonoBehaviour
{
    void Start()
    {
        // Forces the chunk to map the floor and obstacles the moment it spawns (every surface, one per agent type)
        foreach (NavMeshSurface surface in GetComponents<NavMeshSurface>()) surface.BuildNavMesh();
    }
}