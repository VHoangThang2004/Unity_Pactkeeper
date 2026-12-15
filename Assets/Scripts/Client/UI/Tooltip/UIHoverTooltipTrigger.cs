using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Reusable UI hover trigger for HoverTooltipUI.
/// Safe inside ScrollRects (forwards scroll & drag cleanly so list scrolling never breaks),
/// never triggers any Hover SFX, and guarantees zero orphan tooltips on disable/destroy.
/// </summary>
public class UIHoverTooltipTrigger : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerDownHandler,
    IScrollHandler,
    IBeginDragHandler
{
    [SerializeField] private float hoverDelay = 0.12f;
    [SerializeField] private RectTransform anchorOverride;
    [SerializeField] private bool dockToSelf = false;

    private Func<TooltipData> _provider;
    private ScrollRect _cachedParentScrollRect;
    private bool _scrollRectLookedUp;

    public static UIHoverTooltipTrigger Attach(
        GameObject target,
        Func<TooltipData> provider,
        float delay = 0.12f,
        RectTransform anchor = null,
        bool dockToSelfRect = false)
    {
        if (target == null) return null;
        var trigger = target.GetComponent<UIHoverTooltipTrigger>();
        if (trigger == null)
            trigger = target.AddComponent<UIHoverTooltipTrigger>();
        trigger.Configure(provider, delay, anchor, dockToSelfRect);
        return trigger;
    }

    public void Configure(Func<TooltipData> provider, float delay = 0.12f, RectTransform anchor = null, bool dockToSelfRect = false)
    {
        _provider = provider;
        hoverDelay = Mathf.Max(0f, delay);
        anchorOverride = anchor;
        dockToSelf = dockToSelfRect;
    }

    public void ConfigureStatic(TooltipData data, float delay = 0.12f, RectTransform anchor = null, bool dockToSelfRect = false)
    {
        Configure(() => data, delay, anchor, dockToSelfRect);
    }

    private TooltipData ResolveData()
    {
        if (_provider == null)
            return default;

        TooltipData data = _provider.Invoke();
        if (data.AnchorRect == null)
        {
            if (anchorOverride != null)
                data.AnchorRect = anchorOverride;
            else if (dockToSelf)
                data.AnchorRect = transform as RectTransform;
        }
        return data;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (_provider == null || !isActiveAndEnabled)
            return;

        HoverTooltipUI.Show(this, ResolveData, hoverDelay);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        HoverTooltipUI.HideIfOwner(this);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        HoverTooltipUI.HideIfOwner(this);
    }

    public void OnScroll(PointerEventData eventData)
    {
        HoverTooltipUI.HideIfOwner(this);

        // Bubble wheel scroll cleanly to parent ScrollRect so scrollable lists never lock up
        if (transform.parent != null)
            ExecuteEvents.ExecuteHierarchy(transform.parent.gameObject, eventData, ExecuteEvents.scrollHandler);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        HoverTooltipUI.HideIfOwner(this);

        // Hand drag ownership straight to parent ScrollRect so drag-scrolling remains 100% responsive
        var parentScroll = GetParentScrollRect();
        if (parentScroll != null)
        {
            eventData.pointerDrag = parentScroll.gameObject;
            ExecuteEvents.Execute(parentScroll.gameObject, eventData, ExecuteEvents.beginDragHandler);
        }
    }

    private ScrollRect GetParentScrollRect()
    {
        if (!_scrollRectLookedUp)
        {
            _scrollRectLookedUp = true;
            _cachedParentScrollRect = transform.parent != null ? transform.parent.GetComponentInParent<ScrollRect>() : null;
        }
        return _cachedParentScrollRect;
    }

    private void OnDisable()
    {
        HoverTooltipUI.HideIfOwner(this);
    }

    private void OnDestroy()
    {
        HoverTooltipUI.HideIfOwner(this);
    }
}
