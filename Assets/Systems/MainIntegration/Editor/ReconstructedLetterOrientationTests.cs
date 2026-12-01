#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using StoryTell.MainIntegration;
using Systems.InspectionSystem.Scripts;
using Systems.Missions.FindObjects;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class ReconstructedLetterOrientationTests
{
    [UnityTest]
    public IEnumerator ReconstructedLetterOpensAsAnUprightSheet()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Level1.unity");
        yield return new EnterPlayMode();
        yield return null;
        var letter=Object.FindAnyObjectByType<LetterManager>();
        letter.RestoreProgress(true,15,false,true);
        var presentation=Object.FindAnyObjectByType<MainPresentation>();
        Assert.That(presentation.OpenLetter(),Is.True);
        yield return null;
        yield return null;
        var inspection=Object.FindAnyObjectByType<InspectionScript>();
        Assert.That(inspection.IsInspecting,Is.True);
        var document=(InspectableDocument)new SerializedObject(presentation).FindProperty("completedLetter").objectReferenceValue;
        Assert.That(inspection.CurrentTarget,Is.EqualTo(document.gameObject));
        Assert.That(Vector3.Distance(document.inspectionEulerAngles,new Vector3(-65,0,180)),Is.LessThan(.01f));
        yield return MainIntegrationTests.Capture("Library/ReconstructedLetter-current.png",1280,720);
        Object.FindAnyObjectByType<DocumentReader>().ToggleText();
        yield return null;
        var report=new StringBuilder();var camera=Camera.main;report.AppendLine("CAMERA position="+camera.transform.position+" rotation="+camera.transform.eulerAngles);report.AppendLine("TARGET localPosition="+document.transform.localPosition+" localRotation="+document.transform.localEulerAngles+" localScale="+document.transform.localScale);foreach(var renderer in document.GetComponentsInChildren<Renderer>(true)){report.AppendLine("RENDERER "+renderer.name+" enabled="+renderer.enabled+" bounds="+renderer.bounds+" viewport="+camera.WorldToViewportPoint(renderer.bounds.center)+" materials="+string.Join(",",renderer.sharedMaterials.Select(material=>material?material.name+"/"+material.shader.name:"null")));}File.WriteAllText("Library/ReconstructedLetter-orientation-report.txt",report.ToString());
        yield return MainIntegrationTests.Capture("Library/ReconstructedLetter-model-after.png",1280,720);
        inspection.StopInspect();
        yield return new ExitPlayMode();
    }

    [UnityTearDown]
    public IEnumerator Cleanup(){if(Application.isPlaying)yield return new ExitPlayMode();}
}
#endif
