using System;
using System.Collections;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

/// <summary>Mouse wheel and scroll bar for the game's lists, which otherwise only move by dragging.</summary>
[BepInPlugin("de.mrkoby07.bhl.scrolling", "BHL Scrolling", "1.0.1")]
public class ScrollPlugin : BaseUnityPlugin
{
    private static ConfigEntry<bool> bars;
    private static ConfigEntry<float> speed;

    // What the mouse holds: the list's target and where on the handle it was grabbed.
    private static Transform held;
    private static float grabbed;

    private Texture2D paper;
    private UnityEngine.Object menu;
    private float nextLook;

    /// <summary>One list as it is right now. All places are in pixels from the top left.</summary>
    private struct List
    {
        public Transform Target;
        public float Start, Length; // the game moves the target from Start to Start + Length
        public Rect Area, Track, Handle;
    }

    private void Awake()
    {
        bars = Config.Bind("Scrolling", "Show scroll bars", true, "Shows a bar next to lists that are longer than their window.");
        speed = Config.Bind("Scrolling", "Wheel speed", 1f, new ConfigDescription("How far one notch of the mouse wheel goes.", new AcceptableValueRange<float>(.25f, 4)));

        // The game reads the mouse in these two, so a hold on the bar can be kept from it here.
        var harmony = new Harmony(Info.Metadata.GUID);
        harmony.Patch(AccessTools.Method("MotherBrain_Map:equipInput"), prefix: new HarmonyMethod(typeof(ScrollPlugin), nameof(BeforeInventory)));
        harmony.Patch(AccessTools.Method("MotherBrain_FileIO:checkInput"), prefix: new HarmonyMethod(typeof(ScrollPlugin), nameof(BeforeSaves)));
    }

    public static bool BeforeInventory(object __instance, ref IEnumerator __result)
    {
        if (!Scroll(Inventory(__instance))) return true;
        __result = new object[0].GetEnumerator();
        return false;
    }

    public static bool BeforeSaves(object __instance)
    {
        return !Scroll(Saves(__instance));
    }

    /// <summary>Moves the lists. True while the mouse holds a bar.</summary>
    private static bool Scroll(List[] lists)
    {
        var mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        if (!Input.GetMouseButton(0)) held = null;
        foreach (var list in lists)
        {
            if (!list.Target || list.Length < .01f) continue;
            if (bars.Value && Input.GetMouseButtonDown(0) && Wide(list.Track).Contains(mouse))
            {
                held = list.Target;
                // Next to the handle, its middle jumps to the mouse.
                grabbed = mouse.y >= list.Handle.y && mouse.y <= list.Handle.yMax ? mouse.y - list.Handle.y : list.Handle.height / 2;
            }
            if (held == list.Target)
                Move(list, list.Start + (mouse.y - grabbed - list.Track.y) / (list.Track.height - list.Handle.height) * list.Length);
            else if (Input.mouseScrollDelta.y != 0 && list.Area.Contains(mouse) && !Input.GetMouseButton(0))
                Move(list, list.Target.position.y - Input.mouseScrollDelta.y * speed.Value);
        }
        return held;
    }

    private static void Move(List list, float y)
    {
        var place = list.Target.position;
        place.y = Mathf.Clamp(y, list.Start, list.Start + list.Length);
        list.Target.position = place;
    }

    // The bar is thin, but easy to hit.
    private static Rect Wide(Rect track)
    {
        return new Rect(track.x - track.width, track.y, track.width * 3, track.height);
    }

    // The limits below are the ones the game itself uses for dragging.
    private static List[] Inventory(object map)
    {
        var brain = Traverse.Create(map);
        var camera = brain.Field("equipMenuCamera").GetValue<Camera>();
        if (!camera || !camera.enabled) return new List[0];

        var second = brain.Field("inventoryPage").GetValue<int>() == 1 ? "2" : "";
        var group = brain.Field("inventoryGroup" + second).GetValue<Transform>();
        var bottom = brain.Field("inventoryBottom" + second).GetValue<Transform>();
        return new[]
        {
            brain.Field("inventoryPresent").GetValue<bool>()
                ? Measure(camera, "InventoryScrollingHitbox", brain.Field("inventoryPositionTarget" + second).GetValue<Transform>(), 2002.65f, 1999.63f + group.position.y - bottom.position.y)
                : default(List),
            Measure(camera, "StatScrollingHitbox", brain.Field("statPositionTarget").GetValue<Transform>(), 2000, 2000 + .469f * (brain.Field("statFields").GetValue<Array>().Length - 6))
        };
    }

    private static List[] Saves(object files)
    {
        var brain = Traverse.Create(files);
        var slots = brain.Field("totalSaveSlots").GetValue<int>();
        // Page 0 is the list. The others, such as the one for a new character, have nothing to scroll.
        if (slots < 4 || brain.Field("currentPage").GetValue<int>() != 0 || !brain.Field("scrollingAllowed").GetValue<bool>()) return new List[0];

        var list = new List { Target = brain.Field("scrollingTarget").GetValue<Transform>(), Start = 1.563375f, Area = new Rect(0, 0, Screen.width, Screen.height) };
        list.Length = slots * 1.226f - 2.1f - list.Start;
        var height = Screen.height;
        return new[] { Bar(list, new Rect(Screen.width / 2f + height * .62f, height * .08f, height * .012f, height * .84f), 4.9f) };
    }

    private static List Measure(Camera camera, string hitbox, Transform target, float start, float end)
    {
        var box = GameObject.Find(hitbox);
        if (!box) return default(List);
        var bounds = box.GetComponent<Collider>().bounds;
        var from = camera.WorldToScreenPoint(bounds.min);
        var to = camera.WorldToScreenPoint(bounds.max);
        var list = new List { Target = target, Start = start, Length = end - start, Area = Rect.MinMaxRect(Mathf.Min(from.x, to.x), Screen.height - to.y, Mathf.Max(from.x, to.x), Screen.height - from.y) };
        var width = Screen.height * .009f;
        return Bar(list, new Rect(list.Area.xMax - width * 1.5f, list.Area.y + width, width, list.Area.height - width * 2), bounds.size.y);
    }

    private static List Bar(List list, Rect track, float visible)
    {
        list.Track = track;
        var height = Mathf.Max(track.height * visible / (visible + Mathf.Max(list.Length, 0)), track.width * 3);
        var done = list.Length < .01f ? 0 : Mathf.Clamp01((list.Target.position.y - list.Start) / list.Length);
        list.Handle = new Rect(track.x, track.y + (track.height - height) * done, track.width, height);
        return list;
    }

    private void OnGUI()
    {
        if (!bars.Value || Event.current.type != EventType.Repaint) return;
        if (!menu)
        {
            // Looking through the whole level is slow, so not every frame.
            if (Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + .5f;
            menu = FindObjectOfType(AccessTools.TypeByName("MotherBrain_Map")) ?? FindObjectOfType(AccessTools.TypeByName("MotherBrain_FileIO"));
            if (!menu) return;
        }
        if (!paper) paper = (Texture2D)Resources.Load("DynamicTextures/menu_parchment_2x");
        var mouse = Event.current.mousePosition;
        // The game fades with a black picture in front of everything of its own. The bars are in front of that, so they get darker themselves.
        var fader = Traverse.Create(menu).Field("fader").GetValue<Renderer>();
        var light = fader && fader.enabled ? 1 - Mathf.Clamp01(fader.material.color.a) : 1;
        foreach (var list in menu.GetType().Name == "MotherBrain_Map" ? Inventory(menu) : Saves(menu))
        {
            if (!list.Target || list.Length < .01f) continue;
            GUI.color = new Color(0, 0, 0, .6f);
            GUI.DrawTexture(list.Track, Texture2D.whiteTexture);
            var lit = held == list.Target || !held && Wide(list.Track).Contains(mouse);
            var bright = light * (lit ? 1 : .8f);
            GUI.color = new Color(bright, bright, bright);
            // Parchment, because wood would be lost on the wooden post beside the inventory. Cut to length instead of stretched.
            var cut = Mathf.Min(900, 60 * list.Handle.height / list.Handle.width);
            GUI.DrawTextureWithTexCoords(list.Handle, paper, new Rect(880 / 1024f, 1 - (60 + cut) / 1024f, 60 / 1024f, cut / 1024f));
        }
        GUI.color = Color.white;
    }
}
