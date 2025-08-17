using UnityEngine;

public class RotateTowardsUser : MonoBehaviour
{

    [SerializeField] private GameObject CenterEyeAnchor;
    private void OnEnable()
    {
        transform.position = CenterEyeAnchor.transform.position + CenterEyeAnchor.transform.forward * 0.6f;
        transform.rotation = Quaternion.LookRotation(transform.position - CenterEyeAnchor.transform.position);
    }
}
