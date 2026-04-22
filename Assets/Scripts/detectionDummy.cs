using UnityEngine;
using UnityEngine.AI;
using System.Collections;

public class DetectionDummy : MonoBehaviour
{
    private NavMeshAgent agent;
    private RobotController controller;
    private bool isHandlingDetection = false;

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        controller = GetComponent<RobotController>();
    }

    void OnTriggerEnter(Collider other)
    {
        if (isHandlingDetection) return;

        if (other.CompareTag("Liquid"))
        {
            Debug.Log("Liquid detected");
            StartCoroutine(HandleDetection());
        }
    }

    IEnumerator HandleDetection()
    {
        isHandlingDetection = true;

        agent.isStopped = true;
        yield return new WaitForSeconds(1f);
        agent.isStopped = false;

        controller.MoveToRandomPoint();

        isHandlingDetection = false;
    }
}