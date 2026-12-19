using Unity.Collections;
using Unity.Jobs;

namespace GatorDragonGames.JigglePhysics {

public interface IJiggleCustomJob : IJobParallelFor {
    public void Setup(NativeArray<JiggleTreeJobData> trees);
}

}
