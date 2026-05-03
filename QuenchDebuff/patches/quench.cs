using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.GameContent;
using Vintagestory.API.MathTools;
using Vintagestory.API.Client;
using System.Collections.Generic;
using System.Text;
using System;
using Vintagestory.API.Config;

namespace QuenchDebuff.Patches
{

    [HarmonyPatch(typeof(CollectibleBehaviorQuenchable), "GetHeldItemInfo")]
    class Patch
    {
        public static void Postfix(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            if (!dsc.ToString().Contains(Lang.Get("quenchdebuff:quenchable-cracked")) && inSlot.Itemstack.Attributes.HasAttribute("broken"))
            {
                dsc.Append("<font color=\"#bb0000\">");
                dsc.Append(Lang.Get("quenchdebuff:quenchable-cracked"));
                dsc.AppendLine("</font>");
            }
        }
    }


    [HarmonyPatchCategory("teste")]
    internal static class TutorialPatches
    {



        [HarmonyPrefix()]
        [HarmonyPatch(typeof(CollectibleBehaviorBuffable), nameof(CollectibleBehaviorBuffable.applyQuenchableBuffs))]
        public static bool ApplyQuenchableBuffs(CollectibleBehaviorBuffable __instance, ItemStack stack, ItemStack takeBuffsFromStack)
        {

            var powervalue = takeBuffsFromStack.Attributes.GetFloat("powervalue");
            var durationbonus = takeBuffsFromStack.Attributes.GetFloat("durationbonus");

            if (powervalue < 0)
            {
                __instance.AddBuff(stack, new AppliedCollectibleBuff()
                {
                    Code = "hardened",
                    Multiplier = 1 + powervalue,
                    StatCode = "attackpower"
                }, EnumBuffAddType.ReplaceOnDuplicate);
                __instance.AddBuff(stack, new AppliedCollectibleBuff()
                {
                    Code = "hardened",
                    Multiplier = 1 + powervalue,
                    StatCode = "miningspeed"
                }, EnumBuffAddType.ReplaceOnDuplicate);
            }

            if (durationbonus < 0)
            {
                __instance.AddBuff(stack, new AppliedCollectibleBuff()
                {
                    Code = "hardened",
                    Multiplier = 1 + durationbonus,
                    StatCode = "maxdurability"
                }, EnumBuffAddType.ReplaceOnDuplicate);
            }
            return true;
        }


        [HarmonyPrefix()]
        [HarmonyPatch(typeof(CollectibleBehaviorQuenchable), "trySettleWorkItem")]
        public static bool ApplyQuenchedStats(CollectibleBehaviorQuenchable __instance, CollectibleBehaviorQuenchable.MetalPropertyVariant ___metalProps, IWorldAccessor world, ItemStack itemstack, float temperature, string currentState)
        {
            if (itemstack.Attributes.HasAttribute("broken"))
            {
                if (temperature <= ___metalProps.settledTemperature)
                {
                    __instance.SetState(world, itemstack, "settled");
                    itemstack.TempAttributes.RemoveAttribute("willbreak");
                }
                return false;
            }
            return true;
        }

        [HarmonyPrefix()]
        [HarmonyPatch(typeof(CollectibleBehaviorQuenchable), "IsGettingCooled")]
        public static bool IsGettingCooled(CollectibleBehaviorQuenchable __instance, CollectibleBehaviorQuenchable.MetalPropertyVariant ___metalProps, IWorldAccessor world, ItemSlot slot, Vec3d pos, float dt, float temperature)
        {
            if (world.Side == EnumAppSide.Client) return false;

            string currentState = __instance.GetState(slot.Itemstack);
            if ((currentState == "quench" || currentState == "overheat") && temperature < __instance.collObj.GetTemperature(world, slot.Itemstack) - 2)
            {
                float shatterChance = __instance.GetShatterChance(world, slot.Itemstack);

                if (!slot.Itemstack.TempAttributes.HasAttribute("willbreak"))
                {
                    if (slot.Itemstack.Attributes.HasAttribute("broken"))
                    {
                        if (world.Rand.NextDouble() < shatterChance)
                        {
                            world.PlaySoundAt(new AssetLocation("sounds/effect/toolbreak"), pos.X, pos.Y, pos.Z, null, false, 16);
                            world.SpawnCubeParticles(pos, slot.Itemstack, 0.25f, 30, 1, null);

                            slot.Itemstack = null;
                            slot.MarkDirty();
                            return false;
                        }
                    }
                    else
                    {
                        slot.Itemstack.TempAttributes.SetBool("willbreak", world.Rand.NextDouble() < shatterChance);
                    }
                }

                bool willbreak = slot.Itemstack.TempAttributes.GetBool("willbreak");

                if (willbreak && (temperature <= ___metalProps.settledTemperature || world.Rand.NextDouble() < 0.05))
                {
                    if (!slot.Itemstack.Attributes.HasAttribute("broken"))
                    {
                        slot.Itemstack.Attributes.SetBool("broken", true);

                        world.PlaySoundAt(new AssetLocation("sounds/effect/toolbreak"), pos.X, pos.Y, pos.Z, null, false, 16);
                        world.SpawnCubeParticles(pos, slot.Itemstack, 0.25f, 30, 1, null);


                        int quenchIteration = slot.Itemstack.Attributes.GetInt("quenchIteration", 0);
                        quenchIteration += 1;
                        slot.Itemstack.Attributes.SetInt("quenchIteration", quenchIteration);

                        float debuff = Math.Min(quenchIteration * 0.05f, 0.5f);

                        __instance.SetPowerValue(world, slot.Itemstack, -debuff);
                        __instance.SetDurationBonus(world, slot.Itemstack, -debuff);
                        __instance.SetShatterChance(world, slot.Itemstack, 1);

                        slot.Itemstack.Attributes.SetBool("clayCovered", false);


                        List<AppliedCollectibleBuff> buffs = [];
                        var isBuffable = __instance.collObj.GetBehavior<CollectibleBehaviorBuffable>() != null;


                        if (isBuffable)
                        {
                            buffs.Add(new AppliedCollectibleBuff()
                            {
                                Code = "hardened",
                                Multiplier = 1 + __instance.GetDurationBonus(world, slot.Itemstack),
                                StatCode = "maxdurability"
                            });
                            buffs.Add(new AppliedCollectibleBuff()
                            {
                                Code = "hardened",
                                Multiplier = 1 + __instance.GetPowerValue(world, slot.Itemstack),
                                StatCode = "attackpower"
                            });
                            buffs.Add(new AppliedCollectibleBuff()
                            {
                                Code = "hardened",
                                Multiplier = 1 + __instance.GetPowerValue(world, slot.Itemstack),
                                StatCode = "miningspeed"
                            });

                            var applyBuffs = AccessTools.Method(typeof(CollectibleBehaviorQuenchable), "applyBuffs");

                            float percentBroken = (float)__instance.collObj.GetRemainingDurability(slot.Itemstack) / __instance.collObj.GetMaxDurability(slot.Itemstack);
                            applyBuffs.Invoke(__instance, [slot.Itemstack, buffs, EnumBuffAddType.ReplaceOnDuplicate,]);
                            __instance.collObj.SetDurability(slot.Itemstack, (int)(percentBroken * __instance.collObj.GetMaxDurability(slot.Itemstack)));
                        }
                    }

                }
            }
            return false;
        }

    }
}