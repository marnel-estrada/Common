using Unity.Entities;

namespace CommonEcs.Goap {
    public struct AtomAction : IComponentData {
        public readonly Entity agentEntity;

        // Denotes the action where this atom action belongs
        public readonly int actionId;

        // The order number in which this atom action executes 
        // This is zero based (like an index)
        public readonly int orderIndex;
        
        // An optional ID that we can set for easier debugging
        public readonly int debugId;

        // The result when executing the action
        public GoapResult result;

        public bool started;
        
        // We need this such that we don't have to call MarkCanExecute() if its currently 
        // executing. We should not call MarkCanExecute() to an executing action because it will
        // reset the started flag which will run the Start() routine again.
        public bool executing;

        public AtomAction(int actionId, Entity agentEntity, int orderIndex, int debugId = 0) : this() {
            this.agentEntity = agentEntity;
            this.actionId = actionId;
            this.orderIndex = orderIndex;
            this.debugId = debugId;
        }

        public void MarkCanExecute() {
            this.started = false;
            this.result = GoapResult.RUNNING;
        }

        // Utility method to disable the tags upon creation of atom action entities
        public static void DisableTags(ref EntityManager entityManager, Entity atomActionEntity) {
            entityManager.SetComponentEnabled<CanExecute>(atomActionEntity, false);
            entityManager.SetComponentEnabled<Cleanup>(atomActionEntity, false);
        }

        // Enabled for the atom action the agent should run this frame
        public readonly struct CanExecute : IComponentData, IEnableableComponent {
        }

        // Enabled for one frame on every atom action of an agent in AgentState.CLEANUP
        public readonly struct Cleanup : IComponentData, IEnableableComponent {
        }
    }
}