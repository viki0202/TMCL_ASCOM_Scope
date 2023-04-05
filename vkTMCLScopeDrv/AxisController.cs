using ASCOM.Utilities;
using System;

namespace ASCOM.vkTMCLScope
{
    /// Controls an axis.
    /// Responsible for telling the hardware to start and stop slewing.
    /// Keeps trace of the position while doing so.
    /// Can move the axis for a given amount of time or until a position is reached.
    class AxisController : IDisposable
    {
        private TraceLogger traceLogger;

        /// Axis controlled by this object
        private Axis axis;

        /// Helper to keep track of the position along the axis depending on the slew time
        private AxisMovementTracker axisMovementTracker;

        /// Actual hardware controller
        private DeviceController deviceController;

        /// Slew rate to use when moving in the MINUS orientation
        private double minusSlewRate;

        /// Slew rate to use when moving in the PLUS orientation
        private double plusSlewRate;

        /// Build an AxisPositionController object.
        public AxisController(Axis axis, DeviceController deviceController, double minusSlewRate, double plusSlewRate)
        {
            this.traceLogger = new TraceLogger("", "vkTMCLScope AxisPositionController " + axis.ToString());
            this.traceLogger.Enabled = true;
            this.axis = axis;
            this.deviceController = deviceController;
            this.minusSlewRate = minusSlewRate;
            this.plusSlewRate = plusSlewRate;
            this.axisMovementTracker = new AxisMovementTracker();
        }

        /// Return the slew rate corresponding to the given orientation
        private double CalculateSlewRate(Orientation slewOrientation)
        {
            return slewOrientation == Orientation.PLUS ? this.plusSlewRate : this.minusSlewRate;
        }

        /// Return an orientation from the given positive or negative slew rate.
        private Orientation CalculateOrientation(double slewRate)
        {
            return slewRate > 0 ? Orientation.PLUS : Orientation.MINUS;
        }

        /// Whether the axis is currently moving or not
        public Boolean Moving
        {
            get
            {
                return SlewRate != 0;
            }
        }

        /// Current position of the axis
        public double Position
        {
            get
            {
                return this.axisMovementTracker.Position;
            }
            set
            {
                this.axisMovementTracker.Position = value;
                this.Log("Position Set", "New position is  " + value);
            }
        }

        /// Current rate at which the axis is slewing, can be 0 if not moving
        public double SlewRate
        {
            get
            {
                return this.axisMovementTracker.SlewRate;
            }
        }

        /// Move the axis for the given time with the given orientation.
        /// If provided time is null or async is true, will not wait for the move to complete.
        protected void Move(TimeSpan? moveDuration, Orientation orientation, Boolean async)
        {
            this.Log("Move", "duration=" + (moveDuration == null ? "null" : moveDuration.ToString()) + ", orientation=" + orientation + ", async=" + async);
            //Stop any async move
            this.Log("Move", "Stopping any move");
            this.Stop();
            if (moveDuration != null && ((TimeSpan)moveDuration).TotalMilliseconds == 0)
            {
                this.Log("Move", "Nothing to do :)");
                //Nothing to do :)
                return;
            }
            //Tell the device to move
            this.deviceController.Move(this.axis, orientation);
            //Start tracking move position
            this.axisMovementTracker.Start(this.CalculateSlewRate(orientation));

        }

        /// Move the axis with the given orientation.
        /// Return immediatly leaving the axis moving for as long as Stop or another move is not called.
        public void Move(Orientation orientation)
        {
            this.Move(null, orientation);
        }

        /// Move the axis for the given duration with the given orientation.
        /// Return immediatly without waiting for the move to complete.
        public void Move(TimeSpan? moveDuration, Orientation orientation)
        {
            this.Log("Move", "orientation=" + orientation);
            this.Move(moveDuration, orientation, true);
        }

        /// Move the axis until the position changes by the given positionDifference.
        /// Return immediatly without waiting for the move to complete.
        public void Move(double positionDifference)
        {
            this.Log("Move", "positionDifference=" + positionDifference + ", currentPosition=" + this.Position);
            Orientation orientation = this.CalculateOrientation(positionDifference);
            double remainingTimeInSeconds = positionDifference / this.CalculateSlewRate(orientation);
            //Calculates the time difference to reach the given position
            TimeSpan time = TimeSpan.FromSeconds(remainingTimeInSeconds);
            this.Move(time, orientation, true);
        }

        /// Stop the hardware slew and aborts the waiting thread
        public void Stop()
        {
            this.StopMovement();
        }

        /// Stop the movement and the position tracking
        private void StopMovement()
        {
            //Stop the position tracking
            this.axisMovementTracker.Stop();

            //Stop the hardware movement
            this.deviceController.Move(this.axis, null);
        }

        public void Dispose()
        {
            Stop();
            // Clean up the tracelogger and util objects
            traceLogger.Enabled = false;
            traceLogger.Dispose();
            traceLogger = null;
        }

        private void Log(String id, String message)
        {
            this.traceLogger.LogMessage(id + " " + this.axis.ToString(), message);
        }
    }
}
