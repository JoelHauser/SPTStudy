# 8. Assets, UI and IMGUI

## Textures, sprites, clips, materials you create

`Resources.UnloadUnusedAssets` runs on every scene change and sees only native references. One your mod holds in a managed field
doesn't count, so a cached `Texture2D` can be destroyed while you still use it (it turns into a "null" Unity object).
```csharp
_icon = Sprite.Create(tex.KeepLoaded(), rect, pivot).KeepLoaded();   // SPTushonka.Reflection.Il2Cpp
```
`tools/keeploaded.py` adds it to every cached asset; skip temporaries you destroy yourself.

Loading image files: `ImageConversion.LoadImage(texture, bytes, markNonReadable)`. A `byte[]` converts implicitly (it's an
input, so the copy is harmless).

## Pixel work

- `SetPixels32(Color32[])` is fine (input array, copied once).
- Inside pixel loops build colours with object initializers, not constructors (trap 22).
- Off the main thread: `MainThread.AttachToIl2Cpp()` first (trap 21), or compute plain managed arrays and touch Unity only on
  the main thread.

## Meshes

- `mesh.vertices = …; mesh.colors32 = …; mesh.triangles = …` work.
- `Mesh.SetVertices/SetColors/SetNormals/SetTangents(array, start, length, flags)` and `SetIndices` throw
  `InvalidProgramException` (trap 27), and the simpler array overloads forward to them.

## UGUI: custom Graphic

On 4.1, a custom shape was `class Shape : MaskableGraphic { protected override void OnPopulateMesh(VertexHelper vh) {...} }`.
On 5.x that crashed CoreCLR (trap 23). What works:
```csharp
public class Shape : MaskableGraphic
{
    public Shape(IntPtr ptr) : base(ptr) { }
    Mesh _mesh;

    public override void UpdateGeometry()
    {
        try
        {
            _mesh ??= new Mesh { hideFlags = HideFlags.HideAndDontSave };
            _mesh.Clear();
            BuildInto(_mesh);                 // mesh.vertices / colors32 / triangles
            canvasRenderer.SetMesh(_mesh);
        }
        catch (Exception e) { LogOnce(e); }
    }
    public override void OnDestroy() { try { if (_mesh) Destroy(_mesh); } catch { } base.OnDestroy(); }
}
```
Remember `Il2CppInjection.RegisterAll` registers base classes first, and every override is `public`.

Event handlers (`IPointerClickHandler`, `IPointerEnterHandler`...) just need declaring on the injected class.
`Button.onClick.AddListener((UnityAction)(Action)(() => ...))`.

## IMGUI (OnGUI)

Works through an injected MonoBehaviour's `OnGUI`. Differences from Mono:

- `GUI.WindowFunction` is an IL2CPP delegate made from a `System.Action<int>`. Convert once into a field and pass that to
  `GUI.Window`, so the native side never holds a delegate that's been collected:
  ```csharp
  readonly GUI.WindowFunction _drawWindow;
  _drawWindow = (Action<int>)DrawWindow;          // in the constructor
  _rect = GUI.Window(WindowId, _rect, _drawWindow, GUIContent.none, _skin.Window);
  ```
- `GUILayout.*` errors and `ExitGUIException` arrive as `Il2CppException` (trap 12).
- A custom skin: `Object.Instantiate(GUI.skin)` and modify the copy, so the stock skin other mods use stays untouched.
- BepInEx 6's `ConfigurationManager` (shipped in `plugins\sptushonka\ConfigurationManager`) draws with IMGUI as before.
  Your `ConfigEntry<Color>` etc. need a `TomlTypeConverter` (trap 24).

## Reading Unity 6 asset files (external tools)

For tools that read the game's `.assets`/bundles with AssetsTools.NET (Name Plate's icon extractor):

- The bundled `classdata.tpk` predates Unity 6000.5. `Sprite` and `SpriteAtlas` fields don't match and reads fail or return
  garbage. Game files ship without type trees.
- Fix: take the type layouts from AssetRipper's TypeTreeDumps
  (<https://github.com/AssetRipper/TypeTreeDumps>, `6000.5.5f1` was close enough) and build the template field from them.
  Only `Sprite` and `SpriteAtlas` needed it; everything else in `classdata.tpk` still matched.
- **Most UI icons are atlas-packed.** The `Sprite`'s own render data is empty; read `m_SpriteAtlas` and `m_RenderDataKey`, then
  look the key up in the atlas's `m_RenderDataMap` for the texture and rect.
