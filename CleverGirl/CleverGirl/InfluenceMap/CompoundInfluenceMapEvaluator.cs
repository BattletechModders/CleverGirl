using CleverGirl.Helper;
using GraphCoroutines;
using IRBTModUtils.CustomInfluenceMap;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CleverGirl.InfluenceMap
{
    public class CompoundInfluenceMapEvaluator 
    {
        readonly InfluenceMapEvaluator hbsIME;
		AbstractActor unit;

        public CompoundInfluenceMapEvaluator(InfluenceMapEvaluator hbsEvaluator) 
		{
            this.hbsIME = hbsEvaluator;
		}

		public IEnumerable<Instruction> IncrementalEvaluate()
		{
			// Set the unit field, which is used by most methods
			this.unit = hbsIME.unit;

			yield return ControlFlow.Call(Eval_Initialize());
			yield return ControlFlow.Call(Eval_PositionalFactors());
			yield return ControlFlow.Call(Eval_HostileFactors());
			yield return ControlFlow.Call(Eval_AllyFactors());
			yield return ControlFlow.Call(Apply_SprintScaling());

			hbsIME.expectedDamageFactor.LogEvaluation();

			hbsIME.evaluationComplete = true;

			yield return null;
		}

		// Prep the influence map to be evaluated
		private IEnumerable<Instruction> Eval_Initialize()
		{
            Mod.Log.Trace?.Log($"CompoundInfluenceMapEvaluator::Eval_Initialize - entered");

            if (unit == null || unit.BehaviorTree == null || unit.BehaviorTree.movementCandidateLocations == null || unit.BehaviorTree.movementCandidateLocations.Count == 0)
            {
                yield return null; // Nothing to do
            }

            try
            {
				Mod.Log.Trace?.Log($"Resetting the workspace");
				hbsIME.ResetWorkspace();

				Mod.Log.Debug?.Log($"Evaluating {unit?.BehaviorTree?.movementCandidateLocations.Count} locations");
				foreach (MoveDestination moveDestination in unit.BehaviorTree.movementCandidateLocations)
                {

                    if (!hbsIME.IsMovementCandidateLocationReachable(unit, moveDestination))
                    {
                        continue;
                    }

                    AbstractActor abstractActor = null;
                    if (moveDestination is MeleeMoveDestination meleeMoveDestination)
                    {
                        abstractActor = meleeMoveDestination.Target;
                    }

                    PathNode pathNode = moveDestination.PathNode;
					float moveDistance = CalcMaxMoveDistance(moveDestination, unit);

                    float minAngleAvailable = Mathf.Min(unit.Pathing.GetAngleAvailable(moveDistance - pathNode.CostToThisNode), 180f);
                    float angularSelectionResolution = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, BehaviorVariableName.Float_AngularSelectionResolution).FloatVal;
                    float pathNodeAngle = PathingUtil.FloatAngleFrom8Angle(pathNode.Angle);
                    if (abstractActor == null)
                    {
                        for (float angle = 0f; angle < minAngleAvailable; angle += angularSelectionResolution)
                        {
                            hbsIME.WorkspacePushPathNodeAngle(pathNode, pathNodeAngle + angle, moveDestination.MoveType, null);
                            if (angle > 0f)
                            {
                                hbsIME.WorkspacePushPathNodeAngle(pathNode, pathNodeAngle - angle, moveDestination.MoveType, null);
                            }
                        }
                    }
                    else
                    {
                        hbsIME.WorkspacePushPathNodeAngle(pathNode, pathNodeAngle, moveDestination.MoveType, abstractActor);
                    }

                }
			}
			catch (Exception e)
            {
				Mod.Log.Warning?.Log("Failed to Eval_Initialize!", e);
            }

			yield return null;
		}

        private float CalcMaxMoveDistance(MoveDestination moveDestination, AbstractActor actor)
        {
			Mech mech = unit as Mech;
			float maxMove = 0f;
            switch (moveDestination.MoveType)
            {
                case MoveType.Walking:
                    maxMove = unit.MaxWalkDistance;
					break;
                case MoveType.Sprinting:
                    maxMove = unit.MaxSprintDistance;
					break;
                case MoveType.Backward:
                    maxMove = unit.MaxBackwardDistance;
					break;
                case MoveType.Jumping:
					maxMove = mech != null ? mech.JumpDistance : 0;
                    break;
                case MoveType.Melee:
                    maxMove = mech != null ? mech.MaxMeleeEngageRangeDistance : 0;
					break;
            }

			return maxMove;
        }

        // Evaluate position data
        private IEnumerable<Instruction> Eval_PositionalFactors()
		{
            Mod.Log.Trace?.Log($"CompoundInfluenceMapEvaluator::Eval_PositionalFactors - entered");

			// Reset the acculumulator on all workspace entries
            int workspaceIndex = 0;
			while (workspaceIndex < hbsIME.firstFreeWorkspaceEvaluationEntryIndex)
			{
				hbsIME.WorkspaceEvaluationEntries[workspaceIndex].RegularMoveAccumulator = 0f;
				hbsIME.WorkspaceEvaluationEntries[workspaceIndex].SprintMoveAccumulator = 0f;
				workspaceIndex = workspaceIndex + 1;
			}

			InfluenceMapPositionFactor[] positionalFactors = hbsIME.positionalFactors;
			Mod.Log.Debug?.Log($"Evaluating {positionalFactors.Length} position factors");

			int posFactorIndex = 0;
			while (posFactorIndex < positionalFactors.Length)
			{
				InfluenceMapPositionFactor factor = positionalFactors[posFactorIndex];

				float regularWeight = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, factor.GetRegularMoveWeightBVName()).FloatVal;
				float sprintWeight = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, factor.GetSprintMoveWeightBVName()).FloatVal;
                CustomInfluenceMapPositionFactor customFactor = factor as CustomInfluenceMapPositionFactor;
				if (customFactor != null)
				{
					Mod.Log.Debug?.Log($"Fetching weights for custom factor: {customFactor.Name}");
					regularWeight = customFactor.GetRegularMoveWeight(unit);
					sprintWeight = customFactor.GetSprintMoveWeight(unit);
				}

                int num;
				if (regularWeight != 0f || sprintWeight != 0f)
				{
					float minValue = float.MaxValue;
					float maxValue = float.MinValue;
					factor.InitEvaluationForPhaseForUnit(unit);
					for (workspaceIndex = 0; workspaceIndex < hbsIME.firstFreeWorkspaceEvaluationEntryIndex; workspaceIndex = num)
					{
						WorkspaceEvaluationEntry workspaceEvaluationEntry = hbsIME.WorkspaceEvaluationEntries[workspaceIndex];
						MoveType moveType = ((!workspaceEvaluationEntry.HasSprintMove) ? MoveType.Walking : MoveType.Sprinting);
						PathNode pathNode = null;
						if (workspaceEvaluationEntry.PathNodes.ContainsKey(moveType))
						{
							pathNode = workspaceEvaluationEntry.PathNodes[moveType];
						}
						else if (moveType == MoveType.Walking && workspaceEvaluationEntry.PathNodes.ContainsKey(MoveType.Backward))
						{
							pathNode = workspaceEvaluationEntry.PathNodes[MoveType.Backward];
						}
						else
						{
                            using Dictionary<MoveType, PathNode>.KeyCollection.Enumerator enumerator = workspaceEvaluationEntry.PathNodes.Keys.GetEnumerator();
                            if (enumerator.MoveNext())
                            {
                                MoveType current = enumerator.Current;
                                pathNode = workspaceEvaluationEntry.PathNodes[current];
                            }
                        }

						float a = (workspaceEvaluationEntry.FactorValue = factor.EvaluateInfluenceMapFactorAtPosition(unit, workspaceEvaluationEntry.Position, workspaceEvaluationEntry.Angle, moveType, pathNode));
						minValue = Mathf.Min(a, minValue);
						maxValue = Mathf.Max(a, maxValue);
						if (workspaceIndex % 16 == 0)
						{
							yield return null;
						}
						num = workspaceIndex + 1;
					}

					if (minValue >= maxValue)
					{
						yield return null;
					}
					else
					{
						for (workspaceIndex = 0; workspaceIndex < hbsIME.firstFreeWorkspaceEvaluationEntryIndex; workspaceIndex = num)
						{
							WorkspaceEvaluationEntry workspaceEvaluationEntry2 = hbsIME.WorkspaceEvaluationEntries[workspaceIndex];
							float factorValue = workspaceEvaluationEntry2.FactorValue;
                            float factorRatio = (factorValue - minValue) / (maxValue - minValue);
							if (customFactor != null)
                            {
                                if (customFactor.IgnoreFactorNormalization)
                                {
                                    factorRatio = factorValue;
                                }
                            }
                            float regularWeightRatio = factorRatio * regularWeight;
							float springWeightRatio = factorRatio * sprintWeight;
							workspaceEvaluationEntry2.ValuesByFactorName[factor.GetRegularMoveWeightBVName().ToString()] = new EvaluationDebugLogRecord(factorValue, factorRatio, regularWeightRatio, regularWeight, springWeightRatio, sprintWeight);
							hbsIME.WorkspaceEvaluationEntries[workspaceIndex].RegularMoveAccumulator += regularWeightRatio;
							hbsIME.WorkspaceEvaluationEntries[workspaceIndex].SprintMoveAccumulator += springWeightRatio;
							num = workspaceIndex + 1;
						}
						yield return null;
					}
				}

				num = posFactorIndex + 1;
				posFactorIndex = num;
			}
		}

		// Factors based upon opposing units
		private IEnumerable<Instruction> Eval_HostileFactors()
		{
            Mod.Log.Trace?.Log($"CompoundInfluenceMapEvaluator::Eval_HostileFactors - entered");

            for (int i = 0; i < unit.BehaviorTree.enemyUnits.Count; i++)
			{
				(unit.BehaviorTree.enemyUnits[i] as AbstractActor)?.EvaluateExpectedArmor();
			}
			unit.EvaluateExpectedArmor();
			yield return null;

			int intVal = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, BehaviorVariableName.Int_HostileInfluenceCount).IntVal;
			List<ICombatant> hostiles = GetNClosestCombatants(unit.BehaviorTree.enemyUnits, intVal);
			Mod.Log.Debug?.Log($"evaluating vs {hostiles.Count} hostiles");

			InfluenceMapHostileFactor[] hostileFactors = hbsIME.hostileFactors;
			Mod.Log.Debug?.Log($"Evaluating {hostileFactors.Length} hostile factors");

			int hostileFactorIndex = 0;
			while (hostileFactorIndex < hostileFactors.Length)
			{
				InfluenceMapHostileFactor factor = hostileFactors[hostileFactorIndex];
				Mod.Log.Debug?.Log("evaluating " + factor.Name);
				bool specialLogging = false;
				if (factor.Name == "prefer lower damage from hostiles")
				{
					specialLogging = true;
				}

				float regularMoveWeight = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, factor.GetRegularMoveWeightBVName()).FloatVal;
				float sprintMoveWeight = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, factor.GetSprintMoveWeightBVName()).FloatVal;
                CustomInfluenceMapHostileFactor customFactor = factor as CustomInfluenceMapHostileFactor;
				if (customFactor != null)
				{
					Mod.Log.Debug?.Log($"Fetching weights for custom factor: {customFactor.Name}");
					regularMoveWeight = customFactor.GetRegularMoveWeight(unit);
					sprintMoveWeight = customFactor.GetSprintMoveWeight(unit);
				}

                int num2;
				if (regularMoveWeight != 0f || sprintMoveWeight != 0f)
				{
					float minValue = float.MaxValue;
					float maxValue = float.MinValue;
					factor.InitEvaluationForPhaseForUnit(unit);
					for (int workspaceIndex2 = 0; workspaceIndex2 < hbsIME.firstFreeWorkspaceEvaluationEntryIndex; workspaceIndex2 = num2)
					{
						WorkspaceEvaluationEntry workspaceEvaluationEntry = hbsIME.WorkspaceEvaluationEntries[workspaceIndex2];
						workspaceEvaluationEntry.FactorValue = 0f;
						for (int j = 0; j < hostiles.Count; j++)
						{
							ICombatant hostileUnit = hostiles[j];
							MoveType moveType = ((!workspaceEvaluationEntry.HasSprintMove) ? MoveType.Walking : MoveType.Sprinting);
							float num = factor.EvaluateInfluenceMapFactorAtPositionWithHostile(unit, workspaceEvaluationEntry.Position, workspaceEvaluationEntry.Angle, moveType, hostileUnit);
							workspaceEvaluationEntry.FactorValue += num;
							minValue = Mathf.Min(minValue, workspaceEvaluationEntry.FactorValue);
							maxValue = Mathf.Max(maxValue, workspaceEvaluationEntry.FactorValue);
						}
						if (workspaceIndex2 % 16 == 0)
						{
							yield return null;
						}
						num2 = workspaceIndex2 + 1;
					}
					if (specialLogging)
					{
						Mod.Log.Trace?.Log("minVal: " + minValue);
						Mod.Log.Trace?.Log("maxVal: " + maxValue);
					}
					if (minValue >= maxValue)
					{
						yield return null;
					}
					else
					{
						for (int workspaceIndex2 = 0; workspaceIndex2 < hbsIME.firstFreeWorkspaceEvaluationEntryIndex; workspaceIndex2 = num2)
						{
							float factorValue = hbsIME.WorkspaceEvaluationEntries[workspaceIndex2].FactorValue;
                            float num3 = (factorValue - minValue) / (maxValue - minValue);
							if (customFactor != null)
                            {
                                if (customFactor.IgnoreFactorNormalization)
                                {
                                    num3 = factorValue;
                                }
                            }
                            float num4 = num3 * regularMoveWeight;
							float num5 = num3 * sprintMoveWeight;
							hbsIME.WorkspaceEvaluationEntries[workspaceIndex2].RegularMoveAccumulator += num4;
							hbsIME.WorkspaceEvaluationEntries[workspaceIndex2].SprintMoveAccumulator += num5;
							hbsIME.WorkspaceEvaluationEntries[workspaceIndex2].ValuesByFactorName[factor.GetRegularMoveWeightBVName().ToString()] = 
								new EvaluationDebugLogRecord(factorValue, num3, num4, regularMoveWeight, num5, sprintMoveWeight);
							num2 = workspaceIndex2 + 1;
						}
						yield return null;
					}
				}
				num2 = hostileFactorIndex + 1;
				hostileFactorIndex = num2;
			}
		}

		// Factors based upon our allies
		private IEnumerable<Instruction> Eval_AllyFactors()
		{
            Mod.Log.Trace?.Log($"CompoundInfluenceMapEvaluator::Eval_AllyFactors - entered");

            int intVal = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, BehaviorVariableName.Int_AllyInfluenceCount).IntVal;
			List<ICombatant> allies = GetNClosestCombatants(unit.BehaviorTree.GetAllyUnits().ConvertAll((Converter<AbstractActor, ICombatant>)((AbstractActor X) => X)), intVal);
			Mod.Log.Debug?.Log($"evaluating vs {allies.Count} allies");

			InfluenceMapAllyFactor[] allyFactors = hbsIME.allyFactors;
			Mod.Log.Debug?.Log($"Evaluating {allyFactors.Length} ally factors");

			int allyFactorIndex = 0;
			while (allyFactorIndex < allyFactors.Length)
			{
				InfluenceMapAllyFactor factor = allyFactors[allyFactorIndex];
                Mod.Log.Debug?.Log("evaluating " + factor.Name);

				float regularMoveWeight = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, factor.GetRegularMoveWeightBVName()).FloatVal;
				float sprintMoveWeight = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, factor.GetSprintMoveWeightBVName()).FloatVal;
                CustomInfluenceMapAllyFactor customFactor = factor as CustomInfluenceMapAllyFactor;
				if (customFactor != null)
				{
                    Mod.Log.Debug?.Log($"Fetching weights for custom factor: {customFactor.Name}");
					regularMoveWeight = customFactor.GetRegularMoveWeight(unit);
					sprintMoveWeight = customFactor.GetSprintMoveWeight(unit);
				}

                int num2;
				if (regularMoveWeight != 0f || sprintMoveWeight != 0f)
				{
					float minValue = float.MaxValue;
					float maxValue = float.MinValue;
					factor.InitEvaluationForPhaseForUnit(unit);
					for (int workspaceIndex = 0; workspaceIndex < hbsIME.firstFreeWorkspaceEvaluationEntryIndex; workspaceIndex = num2)
					{
						WorkspaceEvaluationEntry workspaceEvaluationEntry = hbsIME.WorkspaceEvaluationEntries[workspaceIndex];
						hbsIME.WorkspaceEvaluationEntries[workspaceIndex].FactorValue = 0f;
						for (int i = 0; i < allies.Count; i++)
						{
							ICombatant allyUnit = allies[i];
							float num = factor.EvaluateInfluenceMapFactorAtPositionWithAlly(unit, workspaceEvaluationEntry.Position, workspaceEvaluationEntry.Angle, allyUnit);
							hbsIME.WorkspaceEvaluationEntries[workspaceIndex].FactorValue += num;
							minValue = Mathf.Min(minValue, hbsIME.WorkspaceEvaluationEntries[workspaceIndex].FactorValue);
							maxValue = Mathf.Max(maxValue, hbsIME.WorkspaceEvaluationEntries[workspaceIndex].FactorValue);
						}
						if (workspaceIndex % 16 == 0)
						{
							yield return null;
						}
						num2 = workspaceIndex + 1;
					}
					if (minValue >= maxValue)
					{
						yield return null;
					}
					else
					{
						for (int j = 0; j < hbsIME.firstFreeWorkspaceEvaluationEntryIndex; j++)
						{
							float factorValue = hbsIME.WorkspaceEvaluationEntries[j].FactorValue;
							float num3 = (factorValue - minValue) / (maxValue - minValue);
                            if (customFactor != null)
                            {
                                if (customFactor.IgnoreFactorNormalization)
                                {
                                    num3 = factorValue;
                                }
                            }
							float num4 = num3 * regularMoveWeight;
							float num5 = num3 * sprintMoveWeight;
							hbsIME.WorkspaceEvaluationEntries[j].RegularMoveAccumulator += num4;
							hbsIME.WorkspaceEvaluationEntries[j].SprintMoveAccumulator += num5;
							hbsIME.WorkspaceEvaluationEntries[j].ValuesByFactorName[factor.GetRegularMoveWeightBVName().ToString()] = new EvaluationDebugLogRecord(factorValue, num3, num4, regularMoveWeight, num5, sprintMoveWeight);
						}
						yield return null;
					}
				}
				num2 = allyFactorIndex + 1;
				allyFactorIndex = num2;
			}
		}

		private IEnumerable<Instruction> Apply_SprintScaling()
		{
            Mod.Log.Trace?.Log($"CompoundInfluenceMapEvaluator::Apply_SprintScaling - entered");

            float sprintBiasMult = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, BehaviorVariableName.Float_SprintWeightBiasMultiplicative).FloatVal;
			float sprintBiasAdd = BehaviorHelper.GetBehaviorVariableValue(unit.BehaviorTree, BehaviorVariableName.Float_SprintWeightBiasAdditive).FloatVal;
			float sprintHysteresisLevel = unit.BehaviorTree.GetSprintHysteresisLevel();
			if (unit.BehaviorTree.HasPriorityTargets() && unit.BehaviorTree.IsOutsideProximityTargetDistance())
			{
				sprintHysteresisLevel = 1f;
			}
			int workspaceIndex = 0;
			while (workspaceIndex < hbsIME.firstFreeWorkspaceEvaluationEntryIndex)
			{
				WorkspaceEvaluationEntry workspaceEvaluationEntry = hbsIME.WorkspaceEvaluationEntries[workspaceIndex];
				workspaceEvaluationEntry.ScaledSprintMoveAccumulator = (workspaceEvaluationEntry.SprintMoveAccumulator * sprintBiasMult + sprintBiasAdd) * sprintHysteresisLevel;
				if (workspaceIndex % 16 == 0)
				{
					yield return null;
				}
				int num = workspaceIndex + 1;
				workspaceIndex = num;
			}
		}

		// Utility methods
		private class CombatantDistanceComparer : IComparer<ICombatant>
		{
			public AbstractActor actingUnit;

			public CombatantDistanceComparer(AbstractActor unit)
			{
				actingUnit = unit;
			}

			public int Compare(ICombatant x, ICombatant y)
			{
				float sqrMagnitude = (x.CurrentPosition - actingUnit.CurrentPosition).sqrMagnitude;
				float sqrMagnitude2 = (y.CurrentPosition - actingUnit.CurrentPosition).sqrMagnitude;
				return sqrMagnitude.CompareTo(sqrMagnitude2);
			}
		}

        private List<ICombatant> GetNClosestCombatants(List<ICombatant> combatants, int count)
		{
			if (combatants.Count > count)
			{
                CombatantDistanceComparer comparer = new(unit);
				combatants.Sort(comparer);
				combatants.RemoveRange(count, combatants.Count - count);
			}
			return combatants;
		}
	}
}
