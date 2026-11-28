using Unity.Entities;

namespace CommonEcs.UtilityBrain {
    public struct UtilityBrain : IComponentData {
        public ValueTypeOption<Entity> currentBestOption;
        
        public readonly Entity agentEntity;

        public UtilityBrain(Entity agentEntity) : this() {
            this.agentEntity = agentEntity;
        }
        
        // Marks the UtilityBrain that is should execute
        public struct ShouldExecute : IComponentData, IEnableableComponent {
        }
    }
}