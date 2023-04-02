
using System;

namespace ASCOM.vkTMCLScope
{
    /// Keeps track of the position of an axis.
    /// Updates the position from the slew rate and the movement start / stop time
    class AxisMovementTracker
    {

        /// Start position before slewing started. Is updated when calling Stop().
        private double position = 0;

        /// Slew rate for the axis
        private double slewRate;

        /// Time at which the slewing started, used to calculate the current position
        private DateTime slewStartTime;

        public AxisMovementTracker()
        {
        }

        /// Calculate the position delta from time represented by the slewStartTime property until now.
        private double CalculateCurrentPositionDelta()
        {
            TimeSpan slewTime = DateTime.Now - this.slewStartTime;
            return slewRate * slewTime.TotalSeconds;
        }

        /// Position of the axis. The value returned is calculated when the axis is moving.
        public double Position
        {
            get
            {
                //If moving, returns calculated position
                if (this.SlewRate != 0)
                {
                    return this.position + this.CalculateCurrentPositionDelta();
                }
                else
                {
                    return this.position;
                }

            }
            set
            {
                this.position = value;
            }
        }

        /// Rate at which the axis is moving
        public double SlewRate
        {
            get
            {
                return this.slewRate;
            }
        }

        /// Start keeping track of the movement with the given slew rate
        public void Start(double slewRate)
        {
            this.slewRate = slewRate;
            this.slewStartTime = DateTime.Now;
        }

        /// Stop keeping track of the movement
        public void Stop()
        {
            this.position += CalculateCurrentPositionDelta();
            this.slewRate = 0;
        }
    }
}

