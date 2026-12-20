namespace Revline.Common
{
    public struct CarDriverInput
    {
        public float Steer;
        public bool Accelerate;
        public bool Reverse;
        public bool LeftBumper;
        public bool RightBumper;
    }

    public interface ICarDriver
    {
        CarDriverInput Poll(DrivableCar car);
    }
}
