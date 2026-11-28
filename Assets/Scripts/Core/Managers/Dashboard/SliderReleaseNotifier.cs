using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>슬라이더를 누름/놓음 알림만 전달(EventTrigger 는 스크롤 이벤트까지 가로채므로 쓰지 않음)</summary>
public class SliderReleaseNotifier : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public System.Action onPress, onRelease;
    public void OnPointerDown(PointerEventData e) => onPress?.Invoke();
    public void OnPointerUp(PointerEventData e) => onRelease?.Invoke();
}
