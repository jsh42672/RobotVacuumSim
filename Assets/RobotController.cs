using UnityEngine;
using UnityEngine.AI;

public class RobotController : MonoBehaviour
{
    public float moveRange = 5f;
    private NavMeshAgent agent;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        MoveToRandomPoint();
    }

    void Update()
    {
        if (!agent.pathPending && agent.remainingDistance <= 0.5f)
        {
            MoveToRandomPoint();
        }
    }

    public void MoveToRandomPoint()
    {
        Vector3 randomDirection = Random.insideUnitSphere * moveRange;
        randomDirection += transform.position;
        randomDirection.y = 0;

        NavMeshHit hit;
        if (NavMesh.SamplePosition(randomDirection, out hit, moveRange, NavMesh.AllAreas))
        {
            agent.SetDestination(hit.position);
        }
    }
}