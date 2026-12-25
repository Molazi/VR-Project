using UnityEngine;

public class RespawnOnFall : MonoBehaviour
{
    [Header("Респавн")]
    [Tooltip("Точка, куда переносится игрок при падении")]
    public Transform respawnPoint;

    [Tooltip("Высота Y, ниже которой игрок считается упавшим")]
    public float fallHeight = -10f;

    // Смещение камеры относительно корня игрока (XR Rig), учитывается при телепорте
    private Vector3 _cameraOffset;

    private void Start()
    {
        if (respawnPoint == null)
        {
            Debug.LogError("RespawnOnFall: не назначена точка респавна!");

            return;
        }

        if (Camera.main != null)
        {
            _cameraOffset = Camera.main.transform.position - transform.position;
        }
        else
        {
            Debug.LogWarning("RespawnOnFall: главная камера не найдена. Смещение не рассчитано.");
        }
    }

    private void Update()
    {
        if (respawnPoint == null) return;
        Vector3 playerPosition = Camera.main != null ? Camera.main.transform.position : transform.position;

        if (playerPosition.y < fallHeight)
        {
            TeleportToRespawn();
        }
    }

    private void TeleportToRespawn()
    {
        // Переносим корень XR Rig (или сам объект) так, чтобы камера оказалась в точке респавна
        if (Camera.main != null)
        {
            transform.position = respawnPoint.position - _cameraOffset;
        }
        else
        {
            transform.position = respawnPoint.position;
        }

        // Поворачиваем игрока по направлению точки респавна
        transform.rotation = respawnPoint.rotation;

        // Гасим скорости, если есть Rigidbody
        Rigidbody rigidbody = GetComponent<Rigidbody>();

        if (rigidbody != null)
        {
            rigidbody.linearVelocity = Vector3.zero;
            rigidbody.angularVelocity = Vector3.zero;
        }

        Debug.Log("Игрок возвращён в точку респавна");
    }
}