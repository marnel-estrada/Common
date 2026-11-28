using CommonEcs.UtilityBrain;

using Unity.Jobs;

[assembly:RegisterGenericJobType(typeof(ConsiderationBaseSystem<BonusTuning, BonusTuningSystem.Processor>.ComputeConsiderationsHasDataJob))]
[assembly:RegisterGenericJobType(typeof(ConsiderationBaseSystem<RankTuning, RankTuningSystem.Processor>.ComputeConsiderationsHasDataJob))]

[assembly:RegisterGenericJobType(typeof(ConsiderationBaseSystem<BonusTuning, BonusTuningSystem.Processor>.ComputeConsiderationsEmptyDataJob))]
[assembly:RegisterGenericJobType(typeof(ConsiderationBaseSystem<RankTuning, RankTuningSystem.Processor>.ComputeConsiderationsEmptyDataJob))]