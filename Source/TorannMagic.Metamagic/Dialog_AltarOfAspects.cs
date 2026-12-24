using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace TorannMagic.Metamagic
{
    public sealed class Dialog_AltarOfAspects : Window
    {
        private readonly Pawn pawn;
        private readonly Building_AltarOfAspects altar;
        private readonly List<MetamagicAbilityHelper.PawnSkillEntry> skills;

        private Vector2 skillsScroll;
        private Vector2 libraryScroll;
        private int classFilter = -1; // -1 = All, 0 = Element, 1 = Impact, 2 = Aether
        private bool freeOnly;

        // Drag-and-drop state
        private AspectInstance draggingInstance;
        private bool dragStartedFromSlot;
        private string dragSourceAbility;
        private int dragSourceSlot = -1;
        private AspectInstance selectedInstance;

        private Rect skillsPanelRect;
        private Rect libraryPanelRect;

        public override Vector2 InitialSize => new Vector2(1020f, 660f);

        public Dialog_AltarOfAspects(Pawn pawn, Building_AltarOfAspects altar)
        {
            this.pawn = pawn;
            this.altar = altar;
            this.skills = pawn != null ? MetamagicAbilityHelper.CollectSkills(pawn) : new List<MetamagicAbilityHelper.PawnSkillEntry>();
            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            draggable = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            var lib = GameComponent_MetamagicLibrary.Current;
            if (lib == null)
            {
                Widgets.Label(inRect, "Metamagic library unavailable.");
                return;
            }

            // Header
            Text.Font = GameFont.Medium;
            string title = pawn != null
                ? "TM_MM_Dialog_Title".Translate(pawn.LabelShortCap)
                : "TM_MM_Dialog_TitleBrowse".Translate();
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 220f, 34f), title);

            // Header summary pill & decipher button
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.75f, 0.85f, 0.95f);
            Widgets.Label(new Rect(inRect.x, inRect.y + 30f, 420f, 18f),
                "TM_MM_Dialog_Summary".Translate(lib.TotalCount, lib.EquippedCount, lib.FreeCount));
            GUI.color = Color.white;

            if (altar?.Map != null)
            {
                int unknownCount = Building_AltarOfAspects.CountUnknownAspects(altar.Map);
                if (unknownCount > 0)
                {
                    var btnRect = new Rect(inRect.xMax - 190f, inRect.y + 4f, 185f, 30f);
                    if (Widgets.ButtonText(btnRect, "TM_MM_Dialog_DecipherButton".Translate(unknownCount)))
                    {
                        Pawn actor = pawn != null && !pawn.Dead && !pawn.Downed
                            ? pawn
                            : null;
                        Thing unknown = actor != null ? Building_AltarOfAspects.FindReachableUnknownAspect(actor, altar.Map) : null;
                        if (actor != null && unknown != null)
                        {
                            Building_AltarOfAspects.DispatchDecipher(actor, altar, unknown);
                            Close();
                            return;
                        }
                    }
                }
            }

            // Divider
            float bodyTop = inRect.y + 54f;
            float bodyHeight = inRect.height - 98f;
            Widgets.DrawLineHorizontal(inRect.x, bodyTop - 4f, inRect.width);

            float gap = 14f;
            float leftWidth = Mathf.Floor((inRect.width - gap) * 0.52f);
            skillsPanelRect = new Rect(inRect.x, bodyTop, leftWidth, bodyHeight);
            libraryPanelRect = new Rect(skillsPanelRect.xMax + gap, bodyTop, inRect.width - leftWidth - gap, bodyHeight);

            DrawSkillsPanel(skillsPanelRect, lib);
            DrawLibraryPanel(libraryPanelRect, lib);

            // Bottom hint / selected aspect bar
            float footerY = inRect.yMax - 36f;
            Widgets.DrawLineHorizontal(inRect.x, footerY - 6f, inRect.width);
            Rect hintRect = new Rect(inRect.x, footerY, inRect.width - 130f, 32f);
            Text.Font = GameFont.Tiny;
            if (draggingInstance != null && draggingInstance.IsEquipped)
            {
                GUI.color = new Color(1f, 0.85f, 0.45f);
                Widgets.Label(hintRect, "TM_MM_Dialog_ReassignWarning".Translate(
                    draggingInstance.assignedPawn.LabelShortCap,
                    GetAbilityLabel(draggingInstance.assignedAbilityDefName)));
                GUI.color = Color.white;
            }
            else if (selectedInstance != null)
            {
                var def = selectedInstance.Def;
                GUI.color = def?.AccentColor ?? Color.gray;
                string ownerText = selectedInstance.IsEquipped ? " — " + selectedInstance.OwnerSkillLabel() : " — " + "TM_MM_Dialog_Available".Translate();
                Widgets.Label(hintRect, $"{selectedInstance.DisplayLabel}{ownerText}\n{def?.BuildStatSummary() ?? ""}");
                GUI.color = Color.white;
            }
            else
            {
                GUI.color = new Color(0.75f, 0.8f, 0.88f);
                Widgets.Label(hintRect, pawn != null ? "TM_MM_Dialog_DragHint".Translate() : "TM_MM_Dialog_BrowseHint".Translate());
                GUI.color = Color.white;
            }

            if (Widgets.ButtonText(new Rect(inRect.xMax - 120f, footerY, 120f, 30f), "TM_MM_Dialog_Close".Translate()))
            {
                Close();
            }

            Text.Font = GameFont.Small;

            // Render floating drag ghost & handle drop outside specific slot rects.
            HandleDragOverlay(lib);
        }

        private void DrawSkillsPanel(Rect rect, GameComponent_MetamagicLibrary lib)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.08f, 0.10f, 0.14f, 0.72f));
            Widgets.DrawBoxSolidWithOutline(rect, Color.clear, new Color(0.28f, 0.34f, 0.44f, 0.8f));

            Text.Font = GameFont.Small;
            GUI.color = new Color(0.92f, 0.94f, 0.98f);
            Widgets.Label(new Rect(rect.x + 10f, rect.y + 6f, rect.width - 20f, 24f), "TM_MM_Dialog_PawnSkills".Translate());
            GUI.color = Color.white;

            // Column headers E / I / A (exact alignment with scrollbar-inset row slots)
            float slotW = 68f;
            float slotH = 44f;
            float slotGap = 6f;
            float slotsTotalW = slotW * 3f + slotGap * 2f;
            float listRightEdge = rect.x + 6f + (rect.width - 12f - 16f);
            float slotsHeaderX = listRightEdge - 6f - slotsTotalW;
            Text.Font = GameFont.Tiny;
            for (int s = 0; s < GameComponent_MetamagicLibrary.SlotsPerSkill; s++)
            {
                var cls = (AspectClass)s;
                var hdr = new Rect(slotsHeaderX + s * (slotW + slotGap), rect.y + 8f, slotW, 20f);
                GUI.color = MetamagicAspectDef.DefaultColorForClass(cls);
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(hdr, MetamagicAspectDef.ClassShortLabel(cls));
                TooltipHandler.TipRegion(hdr, MetamagicAspectDef.ClassLabel(cls));
            }
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            Text.Font = GameFont.Small;

            Rect listOuter = new Rect(rect.x + 6f, rect.y + 32f, rect.width - 12f, rect.height - 38f);
            if (pawn == null)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = new Color(0.7f, 0.75f, 0.82f);
                Widgets.Label(listOuter, "TM_MM_Dialog_BrowseHint".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                return;
            }
            if (skills.Count == 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = new Color(0.7f, 0.75f, 0.82f);
                Widgets.Label(listOuter, "TM_MM_Dialog_NoPawnSkills".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                return;
            }

            float rowH = 56f;
            Rect viewRect = new Rect(0f, 0f, listOuter.width - 16f, skills.Count * (rowH + 4f));
            Widgets.BeginScrollView(listOuter, ref skillsScroll, viewRect);
            for (int i = 0; i < skills.Count; i++)
            {
                var skill = skills[i];
                Rect row = new Rect(0f, i * (rowH + 4f), viewRect.width, rowH);
                Widgets.DrawBoxSolid(row, i % 2 == 0 ? new Color(0.12f, 0.14f, 0.19f, 0.88f) : new Color(0.10f, 0.12f, 0.16f, 0.88f));

                // Skill icon
                Rect iconRect = new Rect(row.x + 6f, row.y + 6f, 44f, 44f);
                if (skill.Icon != null)
                {
                    GUI.DrawTexture(iconRect, skill.Icon);
                }
                else
                {
                    Widgets.DrawBoxSolid(iconRect, new Color(0.22f, 0.26f, 0.34f));
                }

                // Skill name & base stats
                float textX = iconRect.xMax + 8f;
                float slotsStartX = row.xMax - 6f - slotsTotalW;
                float textW = Mathf.Max(60f, slotsStartX - textX - 8f);
                Text.Font = GameFont.Small;
                GUI.color = skill.IsMagic ? new Color(0.72f, 0.88f, 1f) : new Color(1f, 0.86f, 0.65f);
                Widgets.Label(new Rect(textX, row.y + 7f, textW, 22f), skill.Label);
                GUI.color = new Color(0.72f, 0.76f, 0.82f);
                Text.Font = GameFont.Tiny;
                string statLine = BuildSkillStatLine(skill);
                Widgets.Label(new Rect(textX, row.y + 29f, textW, 20f), statLine);
                GUI.color = Color.white;

                // 3 Aspect Slots: Element (0), Impact (1), Aether (2)
                for (int s = 0; s < GameComponent_MetamagicLibrary.SlotsPerSkill; s++)
                {
                    Rect slotRect = new Rect(slotsStartX + s * (slotW + slotGap), row.y + 6f, slotW, slotH);
                    DrawAspectSlot(slotRect, skill, s, lib);
                }
            }
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private void DrawAspectSlot(Rect slotRect, MetamagicAbilityHelper.PawnSkillEntry skill, int slotIndex, GameComponent_MetamagicLibrary lib)
        {
            var cls = (AspectClass)slotIndex;
            Color clsColor = MetamagicAspectDef.DefaultColorForClass(cls);
            AspectInstance slotted = lib.GetSlotted(pawn, skill.DefName, slotIndex);

            bool isDragging = draggingInstance != null;
            bool compatibleDrag = isDragging && draggingInstance.Def != null && GameComponent_MetamagicLibrary.SlotAcceptsClass(slotIndex, draggingInstance.Def.aspectClass);
            bool hovered = Mouse.IsOver(slotRect);

            Color bg = slotted != null
                ? new Color(clsColor.r * 0.25f, clsColor.g * 0.25f, clsColor.b * 0.25f, 0.95f)
                : new Color(0.06f, 0.07f, 0.10f, 0.90f);
            Color border = new Color(clsColor.r, clsColor.g, clsColor.b, slotted != null ? 0.95f : 0.40f);

            if (compatibleDrag)
            {
                border = hovered ? Color.white : clsColor;
                if (hovered) bg = new Color(clsColor.r * 0.42f, clsColor.g * 0.42f, clsColor.b * 0.42f, 0.95f);
            }
            else if (isDragging)
            {
                bg = new Color(0.05f, 0.05f, 0.07f, 0.70f);
                border = new Color(0.25f, 0.25f, 0.28f, 0.55f);
            }

            Widgets.DrawBoxSolid(slotRect, bg);
            Widgets.DrawBoxSolidWithOutline(slotRect, Color.clear, border);

            bool prevWrap = Text.WordWrap;
            Text.WordWrap = false;
            Text.Anchor = TextAnchor.MiddleCenter;
            if (slotted != null)
            {
                var def = slotted.Def;
                GUI.color = def?.AccentColor ?? Color.gray;
                Text.Font = GameFont.Tiny;
                string shortName = slotted.DisplayLabel;
                if (shortName.Length > 10) shortName = shortName.Substring(0, 9) + "…";
                Widgets.Label(slotRect, shortName);
                GUI.color = Color.white;
                TooltipHandler.TipRegion(slotRect, BuildAspectTooltip(slotted, true));
            }
            else
            {
                GUI.color = new Color(clsColor.r, clsColor.g, clsColor.b, 0.55f);
                Text.Font = GameFont.Tiny;
                Widgets.Label(slotRect, MetamagicAspectDef.ClassShortLabel(cls));
                GUI.color = Color.white;
                string emptyTip = isDragging && !compatibleDrag
                    ? "TM_MM_Dialog_SlotMismatch".Translate(MetamagicAspectDef.ClassLabel(cls))
                    : "TM_MM_Dialog_SlotEmpty".Translate(MetamagicAspectDef.ClassLabel(cls));
                TooltipHandler.TipRegion(slotRect, emptyTip);
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = prevWrap;
            Text.Font = GameFont.Small;

            Event ev = Event.current;
            if (hovered && ev.type == EventType.MouseDown && slotted != null)
            {
                if (ev.button == 1)
                {
                    // Right-click unequip
                    lib.UnassignSlot(pawn, skill.DefName, slotIndex);
                    SoundDefOf.Click.PlayOneShotOnCamera();
                    ev.Use();
                }
                else if (ev.button == 0)
                {
                    draggingInstance = slotted;
                    selectedInstance = slotted;
                    dragStartedFromSlot = true;
                    dragSourceAbility = skill.DefName;
                    dragSourceSlot = slotIndex;
                    SoundDefOf.Click.PlayOneShotOnCamera();
                    ev.Use();
                }
            }
            else if (hovered && ev.type == EventType.MouseUp && ev.button == 0 && draggingInstance != null)
            {
                if (compatibleDrag)
                {
                    lib.Assign(draggingInstance, pawn, skill.DefName, slotIndex);
                    SoundDefOf.Tick_High.PlayOneShotOnCamera();
                }
                else
                {
                    SoundDefOf.ClickReject.PlayOneShotOnCamera();
                }
                ClearDrag();
                ev.Use();
            }
        }

        private void DrawLibraryPanel(Rect rect, GameComponent_MetamagicLibrary lib)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.08f, 0.10f, 0.14f, 0.72f));
            bool dropToUnequip = draggingInstance != null && dragStartedFromSlot && Mouse.IsOver(rect);
            Color outline = dropToUnequip ? new Color(1f, 0.55f, 0.45f) : new Color(0.28f, 0.34f, 0.44f, 0.8f);
            Widgets.DrawBoxSolidWithOutline(rect, Color.clear, outline);

            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(rect.x + 10f, rect.y + 6f, rect.width - 135f, 24f), "TM_MM_Dialog_Library".Translate());

            // Free-only checkbox (default OFF so equipped aspects remain visible)
            Text.Font = GameFont.Tiny;
            Widgets.CheckboxLabeled(new Rect(rect.xMax - 125f, rect.y + 6f, 118f, 22f), "TM_MM_Dialog_FreeOnly".Translate(), ref freeOnly);

            // Class filter tabs
            float tabY = rect.y + 32f;
            float tabW = (rect.width - 20f - 12f) / 4f;
            DrawFilterTab(new Rect(rect.x + 10f, tabY, tabW, 24f), -1, "TM_MM_Class_All".Translate(), Color.white);
            DrawFilterTab(new Rect(rect.x + 10f + (tabW + 4f) * 1f, tabY, tabW, 24f), 0, MetamagicAspectDef.ClassShortLabel(AspectClass.Element), MetamagicAspectDef.DefaultColorForClass(AspectClass.Element));
            DrawFilterTab(new Rect(rect.x + 10f + (tabW + 4f) * 2f, tabY, tabW, 24f), 1, MetamagicAspectDef.ClassShortLabel(AspectClass.Impact), MetamagicAspectDef.DefaultColorForClass(AspectClass.Impact));
            DrawFilterTab(new Rect(rect.x + 10f + (tabW + 4f) * 3f, tabY, tabW, 24f), 2, MetamagicAspectDef.ClassShortLabel(AspectClass.Aether), MetamagicAspectDef.DefaultColorForClass(AspectClass.Aether));

            Rect listOuter = new Rect(rect.x + 6f, tabY + 30f, rect.width - 12f, rect.height - (tabY - rect.y) - 36f);
            var filtered = new List<AspectInstance>();
            var all = lib.Instances;
            for (int i = 0; i < all.Count; i++)
            {
                var inst = all[i];
                if (inst == null) continue;
                if (freeOnly && inst.IsEquipped) continue;
                if (classFilter >= 0 && (inst.Def == null || (int)inst.Def.aspectClass != classFilter)) continue;
                filtered.Add(inst);
            }

            if (filtered.Count == 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = new Color(0.7f, 0.75f, 0.82f);
                Widgets.Label(listOuter, lib.TotalCount == 0 ? "TM_MM_Dialog_EmptyLibrary".Translate().ToString() : "—");
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                return;
            }

            float cardH = 62f;
            Rect viewRect = new Rect(0f, 0f, listOuter.width - 16f, filtered.Count * (cardH + 5f));
            Widgets.BeginScrollView(listOuter, ref libraryScroll, viewRect);
            for (int i = 0; i < filtered.Count; i++)
            {
                var inst = filtered[i];
                var def = inst.Def;
                Rect card = new Rect(0f, i * (cardH + 5f), viewRect.width, cardH);
                Color accent = def?.AccentColor ?? Color.gray;
                bool equipped = inst.IsEquipped;
                bool selected = ReferenceEquals(selectedInstance, inst);

                Color rarityColor = def?.RarityColor ?? Color.gray;
                Widgets.DrawBoxSolid(card, equipped
                    ? new Color(0.11f, 0.11f, 0.14f, 0.78f)
                    : new Color(0.14f, 0.17f, 0.22f, 0.94f));
                Widgets.DrawBoxSolid(new Rect(card.x, card.y, 4f, card.height), equipped ? accent * 0.65f : accent);
                if (selected)
                {
                    Widgets.DrawBoxSolidWithOutline(card, Color.clear, accent);
                }
                else if (def != null && def.rarity >= AspectRarity.Rare)
                {
                    Widgets.DrawBoxSolidWithOutline(card, Color.clear, new Color(rarityColor.r, rarityColor.g, rarityColor.b, equipped ? 0.35f : 0.62f));
                }

                // Name + Class tag + Rarity pill
                float tx = card.x + 11f;
                float tw = card.width - 18f;
                Text.Font = GameFont.Small;
                GUI.color = equipped ? new Color(0.78f, 0.80f, 0.85f) : Color.white;
                string className = def != null ? MetamagicAspectDef.ClassLabel(def.aspectClass) : "?";
                string rarityLabel = def != null ? MetamagicAspectDef.RarityLabel(def.rarity) : "?";
                float rarityW = Mathf.Max(68f, Text.CalcSize(rarityLabel).x + 10f);
                Widgets.Label(new Rect(tx, card.y + 4f, tw - rarityW - 6f, 22f), $"{inst.DisplayLabel}  [{className}]");
                Rect rarityRect = new Rect(card.xMax - rarityW - 6f, card.y + 5f, rarityW, 18f);
                Widgets.DrawBoxSolid(rarityRect, new Color(rarityColor.r * 0.22f, rarityColor.g * 0.22f, rarityColor.b * 0.22f, 0.92f));
                Widgets.DrawBoxSolidWithOutline(rarityRect, Color.clear, new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.85f));
                Text.Font = GameFont.Tiny;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = rarityColor;
                Widgets.Label(rarityRect, rarityLabel);
                Text.Anchor = TextAnchor.UpperLeft;

                // Stat pills
                Text.Font = GameFont.Tiny;
                GUI.color = accent;
                Widgets.Label(new Rect(tx, card.y + 24f, tw, 18f), def?.BuildStatSummary() ?? string.Empty);

                // Owner / availability status line (ALWAYS visible per design spec!)
                if (equipped)
                {
                    GUI.color = new Color(1f, 0.78f, 0.36f);
                    Widgets.Label(new Rect(tx, card.y + 41f, tw - 66f, 18f), inst.OwnerSkillLabel());
                    GUI.color = Color.white;
                    if (Widgets.ButtonText(new Rect(card.xMax - 64f, card.y + 39f, 58f, 19f), "TM_MM_Dialog_Unequip".Translate()))
                    {
                        lib.Unassign(inst);
                        SoundDefOf.Click.PlayOneShotOnCamera();
                    }
                }
                else
                {
                    GUI.color = new Color(0.45f, 0.92f, 0.62f);
                    Widgets.Label(new Rect(tx, card.y + 41f, tw, 18f), "TM_MM_Dialog_Available".Translate());
                }
                GUI.color = Color.white;

                TooltipHandler.TipRegion(card, BuildAspectTooltip(inst, false));

                Event ev = Event.current;
                if (Mouse.IsOver(card) && ev.type == EventType.MouseDown && ev.button == 0)
                {
                    selectedInstance = inst;
                    if (pawn != null && def != null)
                    {
                        draggingInstance = inst;
                        dragStartedFromSlot = false;
                        dragSourceAbility = null;
                        dragSourceSlot = -1;
                        SoundDefOf.Click.PlayOneShotOnCamera();
                    }
                    ev.Use();
                }
            }
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
        }

        private void DrawFilterTab(Rect rect, int filterValue, string label, Color color)
        {
            bool active = classFilter == filterValue;
            Widgets.DrawBoxSolid(rect, active
                ? new Color(color.r * 0.32f, color.g * 0.32f, color.b * 0.32f, 0.95f)
                : new Color(0.12f, 0.14f, 0.18f, 0.85f));
            Widgets.DrawBoxSolidWithOutline(rect, Color.clear, active ? color : new Color(0.30f, 0.35f, 0.42f, 0.7f));
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = active ? Color.white : color;
            Widgets.Label(rect, label);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            if (Widgets.ButtonInvisible(rect))
            {
                classFilter = filterValue;
                SoundDefOf.Click.PlayOneShotOnCamera();
            }
        }

        private void HandleDragOverlay(GameComponent_MetamagicLibrary lib)
        {
            if (draggingInstance == null) return;

            Event ev = Event.current;
            if (ev.type == EventType.Repaint)
            {
                Vector2 pos = ev.mousePosition;
                var def = draggingInstance.Def;
                Color accent = def?.AccentColor ?? Color.white;
                Rect ghost = new Rect(pos.x - 68f, pos.y - 22f, 136f, 44f);
                Widgets.DrawBoxSolid(ghost, new Color(0.08f, 0.10f, 0.15f, 0.94f));
                Widgets.DrawBoxSolidWithOutline(ghost, Color.clear, accent);
                Text.Anchor = TextAnchor.MiddleCenter;
                Text.Font = GameFont.Tiny;
                GUI.color = Color.white;
                Widgets.Label(ghost, draggingInstance.DisplayLabel);
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }
            else if (ev.type == EventType.MouseUp && ev.button == 0)
            {
                if (dragStartedFromSlot && Mouse.IsOver(libraryPanelRect))
                {
                    lib.UnassignSlot(pawn, dragSourceAbility, dragSourceSlot);
                    SoundDefOf.Click.PlayOneShotOnCamera();
                }
                ClearDrag();
                ev.Use();
            }
        }

        private void ClearDrag()
        {
            draggingInstance = null;
            dragStartedFromSlot = false;
            dragSourceAbility = null;
            dragSourceSlot = -1;
        }

        private static string BuildSkillStatLine(MetamagicAbilityHelper.PawnSkillEntry s)
        {
            string cost = s.ResourceCost > 0f ? $"{s.ResourceCost:0.#}" : "0";
            string warmup = s.WarmupSeconds > 0f ? $"{s.WarmupSeconds:0.#}s" : "0s";
            string cd = s.CooldownSeconds > 0f ? $"{s.CooldownSeconds:0.#}s" : "0s";
            return "TM_MM_Dialog_SkillLine".Translate(cost, warmup, cd);
        }

        private static string BuildAspectTooltip(AspectInstance inst, bool inSlot)
        {
            var def = inst.Def;
            if (def == null) return inst.DisplayLabel;
            string cls = MetamagicAspectDef.ClassLabel(def.aspectClass);
            string rarity = MetamagicAspectDef.RarityLabel(def.rarity);
            string status = inst.IsEquipped
                ? inst.OwnerSkillLabel()
                : "TM_MM_Dialog_Available".Translate().ToString();
            string tip = $"{def.LabelCap} [{rarity}]\n{cls}\n{def.description}\n\n{def.BuildStatSummary()}\n\n{status}";
            if (inSlot) tip += "\n\n" + "TM_MM_Dialog_DragHint".Translate();
            return tip;
        }

        private static string GetAbilityLabel(string abilityDefName)
        {
            if (string.IsNullOrEmpty(abilityDefName)) return "?";
            var def = DefDatabase<AbilityDef>.GetNamedSilentFail(abilityDefName)
                ?? DefDatabase<TMAbilityDef>.GetNamedSilentFail(abilityDefName) as Def;
            return def?.LabelCap.ToString() ?? abilityDefName;
        }
    }
}
