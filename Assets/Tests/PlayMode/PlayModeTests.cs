using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class PlayModeTests
{
    private Camera _testCamera;
    private TutorialSpotlightView _spotlight;
    private TutorialDialogBoxUI _dialog;

    [SetUp]
    public void SetUp()
    {
        var camGo = new GameObject("TestCamera");
        _testCamera = camGo.AddComponent<Camera>();
        _testCamera.orthographic = true;
        _testCamera.orthographicSize = 5f;
        _testCamera.transform.position = new Vector3(4.5f, 3.5f, -10f);
    }

    [TearDown]
    public void TearDown()
    {
        if (_spotlight != null)
            Object.Destroy(_spotlight.gameObject);
        if (_dialog != null)
            Object.Destroy(_dialog.gameObject);
        if (_testCamera != null)
            Object.Destroy(_testCamera.gameObject);
    }

    [UnityTest]
    public IEnumerator TutorialSpotlight_FocusWorldCell_ShowsTightCutoutAndHidesCleanly()
    {
        var prefab = Resources.Load<TutorialSpotlightView>(TutorialSpotlightView.ResourcePrefabPath);
        Assert.IsNotNull(prefab, "Missing TutorialSpotlight.prefab.");

        _spotlight = Object.Instantiate(prefab);
        yield return null;

        bool focused = _spotlight.FocusWorldCell(new Vector2Int(4, 3), _testCamera, instant: true);
        yield return null;

        Assert.IsTrue(focused);
        Assert.IsTrue(_spotlight.IsVisible);
        Assert.Greater(_spotlight.CurrentHoleCanvasRect.width, 0f);
        Assert.Greater(_spotlight.CurrentHoleCanvasRect.height, 0f);

        _spotlight.HideImmediate();
        yield return null;

        Assert.IsFalse(_spotlight.IsVisible);
    }

    [UnityTest]
    public IEnumerator TutorialDialogBox_ShowAndSwitchPositions_UpdatesStateCleanly()
    {
        var prefab = Resources.Load<TutorialDialogBoxUI>("UI/TutorialDialogBox");
        Assert.IsNotNull(prefab, "Missing TutorialDialogBox.prefab.");

        _dialog = Object.Instantiate(prefab);
        yield return null;

        _dialog.Show("Tutorial", "Inspect Paladin passive.", DialogPosition.Bottom, showContinueHint: true);
        yield return null;

        Assert.IsTrue(_dialog.IsVisible);
        Assert.AreEqual(DialogPosition.Bottom, _dialog.CurrentPosition);

        _dialog.SetPosition(DialogPosition.Top);
        yield return null;
        Assert.AreEqual(DialogPosition.Top, _dialog.CurrentPosition);

        _dialog.SetPosition(DialogPosition.BottomAboveSkillBar);
        yield return null;
        Assert.AreEqual(DialogPosition.BottomAboveSkillBar, _dialog.CurrentPosition);

        _dialog.Hide();
        yield return null;
        Assert.IsFalse(_dialog.IsVisible);
    }
}
