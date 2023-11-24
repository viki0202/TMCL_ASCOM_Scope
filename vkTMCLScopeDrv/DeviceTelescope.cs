using ASCOM.DeviceInterface;

using System;
using ASCOM;
using ASCOM.Utilities;
using ASCOM.Astrometry.AstroUtils;
using System.Collections;
using System.Globalization;
using System.Runtime.InteropServices;

namespace ASCOM.vkTMCLScope
{
    [Guid("045b2ced-6f70-4a3a-8483-1891f235deb1")]
    [ClassInterface(ClassInterfaceType.None)]
    public class Telescope : ITelescopeV3, IDisposable
    {
        /// ASCOM DeviceID (COM ProgID) for this driver.
        /// The DeviceID is used by ASCOM applications to load the driver at runtime.
        internal static string driverID = "ASCOM.vkTMCLScope.Telescope";

        /// Driver description that displays in the ASCOM Chooser.
        private static string driverDescription = "vkTMCLScope driver v0.12";

        /// Right ascension and declination speed of the device in sideral multiple (earth rotation multiple)
        internal static double rightAscensionSideralRatePlus = 9;//8X Sideral Rate + 1 for earth rotation
        internal static double rightAscensionSideralRateMinus = 7;//8X Sideral Rate - 1 for earth rotation
        internal static double declinationSideralRatePlus = 8;
        internal static double declinationSideralRateMinus = 8;

        internal static double Deklinacja = 89.7740388889;
        internal static double Rektascensja = 21.278889;
        internal static DateTime Then_dec = DateTime.MinValue;
        internal static DateTime Then_ra = DateTime.MinValue; 

        /// COM port for arduino access
        internal static string comPort = "";

        /// Enable logging
        internal static bool traceState = false;

        /// ASCOM Utilities object, used only to calculate dates
        private Util utilities = new Util();
		  AstroUtils astroUtilities = new AstroUtils();

        /// Logger
        private TraceLogger tl;

        /// Handles the communication with the arduino
        private DeviceController deviceController;

        private bool vk_parking;  
        private bool vk_slewing;           
        private bool vk_traking = false; 
        private int vk_speed;

        private double Rate_dec;
        private double Rate_ra;
        private double Rate_tr = 1d/3600d;

        public ArrayList actionsArrayList;
		  

        /// Controller for each axis, talks with the device controller to start / stop movement, keeps track of the position while doing so
        private AxisController[] axisControllers;

        public Telescope()
        {
            // Read device configuration from the ASCOM Profile store
            ReadProfile();

            tl = new TraceLogger("", "vkTMCLScope");
            tl.Enabled = traceState;
            tl.LogMessage("Telescope", "Starting initialisation");

            deviceController = new DeviceController();

            //Setup the axes
            axisControllers = new AxisController[2];
            axisControllers[(int)Axis.RA] = new AxisController(Axis.RA, this.deviceController, -Constants.RA_PER_SECOND * rightAscensionSideralRateMinus, Constants.RA_PER_SECOND * rightAscensionSideralRatePlus);
            axisControllers[(int)Axis.DEC] = new AxisController(Axis.DEC, this.deviceController, -Constants.DEGREES_PER_SECOND * declinationSideralRateMinus, Constants.DEGREES_PER_SECOND * declinationSideralRatePlus);
            tl.LogMessage("Telescope", "Completed initialisation");
            actionsArrayList = new ArrayList();

            actionsArrayList.Add("CanMoveAxis"); //can move Alt, Azm
            //actionsArrayList.Add("MoveAxis"); //not sure how to implement
            actionsArrayList.Add("SlewToAltAz"); //functional
            actionsArrayList.Add("Slewing"); //untested, not written?
            actionsArrayList.Add("AbortSlew"); //functional
            actionsArrayList.Add("Altitude"); //functional
            //vk actionsArrayList.Add("Azimuth");  //functional
            actionsArrayList.Add("SyncToAltAz"); //functional
            actionsArrayList.Add("SupportedActions"); //redundant
        }


        #region Common properties and methods.

        /// Displays the Setup Dialog form.
        /// If the user clicks the OK button to dismiss the form, then
        /// the new settings are saved, otherwise the old values are reloaded.
        /// THIS IS THE ONLY PLACE WHERE SHOWING USER INTERFACE IS ALLOWED!
        public void SetupDialog()
        {
            // Only show the setup dialog if not connected
            if (this.deviceController.Connected)
            {
                System.Windows.Forms.MessageBox.Show("Already connected, just press OK");
                return;
            }

            using (SetupDialogForm setupDialogForm = new SetupDialogForm())
            {
                var result = setupDialogForm.ShowDialog();
                if (result == System.Windows.Forms.DialogResult.OK)
                {
                    WriteProfile(); // Persist device configuration values to the ASCOM Profile store
                }
            }
        }

        public string vkCommandVersion(byte[] cmd_ba)
        {
            return deviceController.vkCommandVersion(cmd_ba);
        }

        public int vkCommandSpeed(byte[] cmd_ba)
        {
            return deviceController.vkCommandSpeed(cmd_ba);
        }

        public void CommandBlind(string command, bool raw)
        {
            CheckConnected("CommandBlind");
            // Call CommandString and return as soon as it finishes
            this.CommandString(command, raw);
        }

        public bool CommandBool(string command, bool raw)
        {
            CheckConnected("CommandBool");
            return deviceController.CommandBool(command);
        }

        public string CommandString(string command, bool raw)
        {
            CheckConnected("CommandString");
            return deviceController.CommandString(command);
        }

        public bool Connected
        {
            get
            {
                tl.LogMessage("Tel Connected Get", this.deviceController.Connected.ToString());
                return this.deviceController.Connected;
            }
            set
            {
                tl.LogMessage("Connected Setvk", value.ToString());
                if (value == this.deviceController.Connected)
                {
                    tl.LogMessage("vk", "1");
                    return;
                }
                if (value)
                {
                    tl.LogMessage("vk", "2 " + comPort);
                    this.deviceController.Connect(comPort);
                }
                else
                {
                    tl.LogMessage("vk", "3");
                    this.deviceController.Disconnect();
                }
            }
        }

        public string Description
        {
            get
            {
                byte[] version_rqst = {0x01, 0x88, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00};

                string retval = this.vkCommandVersion(version_rqst);

                tl.LogMessage("Description Get", retval);
                return retval;
            }
        }

        public string DriverInfo
        {
            get
            {
                Version version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                string driverInfo = "Information about the driver itself. Version: " + DriverVersion;
                tl.LogMessage("DriverInfo Get", driverInfo);
                return driverInfo;
            }
        }

        public string DriverVersion
        {
            get
            {
                Version version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                string driverVersion = String.Format(CultureInfo.InvariantCulture, "{0}.{1}", version.Major, version.Minor);
                tl.LogMessage("DriverVersion Get", driverVersion);
                return driverVersion;
            }
        }

        public short InterfaceVersion
        {
            get
            {
                tl.LogMessage("InterfaceVersion Get", "3");
                return 3;
            }
        }

        public string Name
        {
            get
            {
                string name = "vkTMCLScope 001";
                tl.LogMessage("Name Get", name);
                return name;
            }
        }

        #endregion

        #region ITelescope Implementation
        public void AbortSlew()
        {
            tl.LogMessage("AbortSlew", "Implemented");

            byte[] stp_rqst = {0x01, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00};
            this.vkCommandSpeed(stp_rqst);
        }

        public AlignmentModes AlignmentMode
        {
            get
            {
	            tl.LogMessage("AlignmentMode Get", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("AlignmentMode", false);
            }
        }

        public double Altitude
        {
            get
            {
                tl.LogMessage("Altitude", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("Altitude", false);
            }
        }

        public double ApertureArea
        {
            get
            {
                tl.LogMessage("ApertureArea Get", "Implemented");
                return (((ApertureDiameter * ApertureDiameter)/4.0) * Math.PI);
            }
        }

        public double ApertureDiameter
        {
            get
            {
                tl.LogMessage("ApertureDiameter Get", "Implemented");
                return 0.200;
            }
        }

		public bool AtHome
		{
			get
			{
				tl.LogMessage("AtHome", "Get - " + false.ToString());
				return false;
			}
		}

		public bool AtPark
		{
			get
			{
				tl.LogMessage("AtPark", "Get " + vk_parking.ToString());
				return vk_parking;
			}
		}

		public IAxisRates AxisRates(TelescopeAxes Axis)
		{
			tl.LogMessage("AxisRates", "Get - " + Axis.ToString());
			return new AxisRates(Axis);
		}

		public double Azimuth
		{
			get
			{
				tl.LogMessage("Azimuth", "Not implemented");
				throw new ASCOM.PropertyNotImplementedException("Azimuth", false);
			}
		}

		public bool CanFindHome
		{
			get
			{
				tl.LogMessage("CanFindHome", "Get - " + false.ToString());
				return false;
			}
		}

		public bool CanMoveAxis(TelescopeAxes Axis)
		{
			tl.LogMessage("CanMoveAxis", "Get - " + Axis.ToString());
			switch (Axis)
			{
				case TelescopeAxes.axisPrimary: return true;
				case TelescopeAxes.axisSecondary: return true;
				case TelescopeAxes.axisTertiary: return false;
				default: throw new InvalidValueException("CanMoveAxis", Axis.ToString(), "0 to 2");
			}
		}

        public bool CanPark
        {
            get
            {
	            tl.LogMessage("CanPark", "Get - " + true.ToString());
	            return true;
            }
        }

        public bool CanPulseGuide
        {
            get
            {
                tl.LogMessage("CanPulseGuide", "Get - " + true.ToString());
                return true;
            }
        }

        public bool CanSetDeclinationRate
        {
            get
            {
                tl.LogMessage("CanSetDeclinationRate", "Get - " + false.ToString());
                return false;
            }
        }

        public bool CanSetGuideRates
        {
            get
            {
                tl.LogMessage("CanSetGuideRates", "Get - " + false.ToString());
                return false;
            }
        }

        public bool CanSetPark
        {
            get
            {
                tl.LogMessage("CanSetPark", "Get - " + false.ToString());
                return false;
            }
        }

        public bool CanSetPierSide
        {
            get
            {
                tl.LogMessage("CanSetPierSide", "Get - " + false.ToString());
                return false;
            }
        }

        public bool CanSetRightAscensionRate
        {
            get
            {
                tl.LogMessage("CanSetRightAscensionRate", "Get - " + false.ToString());
                return false;
            }
        }

        public bool CanSetTracking
        {
            get
            {
                tl.LogMessage("CanSetTracking", "Get - " + true.ToString());
                return true;
            }
        }

        public bool CanSlew
        {
            get
            {
                tl.LogMessage("CanSlew", "Get - " + true.ToString());
                return true;
            }
        }

        public bool CanSlewAltAz
        {
            get
            {
                tl.LogMessage("CanSlewAltAz", "Get - " + false.ToString());
                return false;
            }
        }

        public bool CanSlewAltAzAsync
        {
            get
            {
                tl.LogMessage("CanSlewAltAzAsync", "Get - " + false.ToString());
                return false;
            }
        }

	    public bool CanSlewAsync
	    {
	        get
	        {
	            tl.LogMessage("CanSlewAsync", "Get - " + true.ToString());
	            return true;
	        }
	    }

	    public bool CanSync
	    {
	        get
	        {
	            tl.LogMessage("CanSync", "Get - " + true.ToString());
	            return true;
	        }
	    }

        public bool CanSyncAltAz
        {
            get
            {
                tl.LogMessage("CanSyncAltAz", "Get - " + false.ToString());
                return false;
            }
        }

        public bool CanUnpark
        {
            get
            {
                tl.LogMessage("CanUnpark", "Get - " + true.ToString());
                return true;
            }
        }

		public double Declination
		{
			get
			{
				DateTime now = DateTime.Now;

				if(Then_dec == DateTime.MinValue){
					tl.LogMessage("Declination", ":" + utilities.DegreesToDMS(Deklinacja, ":", ":"));
				}
				else{
					TimeSpan ts = now.Subtract(Then_dec);
					Then_dec = DateTime.Now;
					tl.LogMessage("Declination", ":" + utilities.DegreesToDMS(Deklinacja, ":", ":") + " t:" + ts.TotalSeconds + " r:" + Rate_dec);
					if(true == vk_slewing)
					Deklinacja += Rate_dec*ts.TotalSeconds;
				}

				return Deklinacja;
			}
		}

        public double DeclinationRate
        {
            get
            {
                double declination = 0.0;
                tl.LogMessage("DeclinationRate", "Get - " + declination.ToString());
                return declination;
            }
            set
            {
                tl.LogMessage("DeclinationRate Set", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("DeclinationRate", true);
            }
        }

        public PierSide DestinationSideOfPier(double RightAscension, double Declination)
        {
            tl.LogMessage("DestinationSideOfPier Get", "Not implemented");
            throw new ASCOM.PropertyNotImplementedException("DestinationSideOfPier", false);
        }

        public bool DoesRefraction
        {
            get
            {
                tl.LogMessage("DoesRefraction Get", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("DoesRefraction", false);
            }
            set
            {
                tl.LogMessage("DoesRefraction Set", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("DoesRefraction", true);
            }
        }

        public EquatorialCoordinateType EquatorialSystem
        {
            get
            {
                EquatorialCoordinateType equatorialSystem = EquatorialCoordinateType.equTopocentric;
                tl.LogMessage("DeclinationRate", "Get - " + equatorialSystem.ToString());
                return equatorialSystem;
            }
        }

        public void FindHome()
        {
            tl.LogMessage("FindHome", "Not implemented");
            throw new ASCOM.MethodNotImplementedException("FindHome");
        }

        public double FocalLength
        {
            get
            {
                tl.LogMessage("FocalLength Get", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("FocalLength", false);
            }
        }

	    public double GuideRateDeclination
	    {
	        get
	        {
	            tl.LogMessage("GuideRateDeclination Get", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("GuideRateDeclination", false);
	        }
	        set
	        {
	            tl.LogMessage("GuideRateDeclination Set", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("GuideRateDeclination", true);
	        }
	    }

	    public double GuideRateRightAscension
	    {
	        get
	        {
	            tl.LogMessage("GuideRateRightAscension Get", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("GuideRateRightAscension", false);
	        }
	        set
	        {
	            tl.LogMessage("GuideRateRightAscension Set", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("GuideRateRightAscension", true);
	        }
	    }

	    public bool IsPulseGuiding
	    {
	        get
	        {
	            tl.LogMessage("IsPulseGuiding Get", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("IsPulseGuiding", false);
	        }
	    }

        public void MoveAxis(TelescopeAxes Axis, double Rate)
        {
            Then_dec = DateTime.Now;
            Then_ra = DateTime.Now;
            tl.LogMessage("MoveAxis", "TelescopeAxis: " + Axis.ToString() + "Rate: " + Rate.ToString());

            if (Axis == TelescopeAxes.axisTertiary)
            {
                throw new ASCOM.InvalidValueException("TelescopeAxes", Axis.ToString(), "No ternary axis on ST-4");
            }
            IRate axisRate = this.AxisRates(Axis)[1];
            if (Math.Abs(Rate) > axisRate.Maximum || Math.Abs(Rate) < axisRate.Minimum)
            {
                throw new ASCOM.InvalidValueException("AxisRate", Rate.ToString(), axisRate.Minimum + ".." + axisRate.Maximum);
            }

            if (Rate == 0)
            {
            }
            else
            {
                if(TelescopeAxes.axisPrimary == Axis){
                    if(-Rate_ra == Rate){
                        Rate_ra = 0;
                    }
                    else{
                        Rate_ra = Rate;
                    }
                }


                if(TelescopeAxes.axisSecondary == Axis){
                    if(-Rate_dec == Rate){
                        Rate_dec = 0;
                    }
                    else{
                        Rate_dec = Rate;
                    }
                }
                tl.LogMessage("vk", "ra " + Rate_ra + " dec " + Rate_dec);
                if( (0 == Rate_ra) && (0 == Rate_dec)){
                    vk_slewing = false;
                }
                else{
                    vk_slewing = true;
                }
            }
        }

        public void Park()
        {
            tl.LogMessage("-vPark","p "+vk_parking.ToString()+" s "+vk_slewing.ToString()+" t "+ vk_traking.ToString());
            vk_parking = true;
        }

        public void PulseGuide(GuideDirections Direction, int Duration)
        {
            tl.LogMessage("PulseGuide", "Not implemented");
            throw new ASCOM.MethodNotImplementedException("PulseGuide");
        }

        public double RightAscension
        {
            get
            {
                DateTime now = DateTime.Now;
                if(Then_ra == DateTime.MinValue){
                    tl.LogMessage("RightAscension", ":" + utilities.HoursToHMS(Rektascensja));                 
                }
                else{
                    TimeSpan ts = now.Subtract(Then_ra);
                    Then_ra = DateTime.Now;
                    
                    if(true == vk_slewing){
                        if(0 == vk_speed){
                            if(Rate_ra > 0){
                                byte[] spd_rqst = {0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x2D, 0x75}; //left 40x?
                                vk_speed = this.vkCommandSpeed(spd_rqst);

                                tl.LogMessage("Scope_slew_left:", vk_speed.ToString());

                            }else if(Rate_ra < 0)
                            {
                                byte[] spd_rqst = {0x01, 0x02, 0x00, 0x00, 0x00, 0x00, 0x2D, 0x75}; //right 40x?
                                vk_speed = this.vkCommandSpeed(spd_rqst);

                                tl.LogMessage("Scope_slew_right:", vk_speed.ToString());
                            }
                            else{

                            }
                            

                        }
                        tl.LogMessage("RightAscension", ":" + utilities.HoursToHMS(Rektascensja) + "\tt:" + ts.TotalSeconds + "\tr:" + Rate_ra);
                        Rektascensja -= (Rate_ra*ts.TotalSeconds);
                        return Rektascensja;
                    }
                    if(false == vk_traking){
                        if(0 != vk_speed){

					        byte[] spd_rqst = {0x01, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00};
                            vk_speed = this.vkCommandSpeed(spd_rqst);

                            tl.LogMessage("Scope_stp_speed:", vk_speed.ToString());
                        }

                        tl.LogMessage("vktrack", ":" + utilities.HoursToHMS(Rektascensja)  + "\tr:" + Rate_tr);
                        Rektascensja += (Rate_tr*ts.TotalSeconds);  
                    }  
                    else
                    {
                        if(0 == vk_speed){
                            byte[] spd_rqst = {0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x01, 0x68};
        					vk_speed = this.vkCommandSpeed(spd_rqst);

                            tl.LogMessage("Scope_trk_speed:", vk_speed.ToString());
                        }

                        tl.LogMessage("vktrack", ":" + utilities.HoursToHMS(Rektascensja)  + "\tr:" + Rate_tr);
                    }

                }
                 
	            return Rektascensja;
            }
        }

        public double RightAscensionRate
        {
            get
            {
                double rightAscensionRate = 0.0;
                tl.LogMessage("RightAscensionRate", "Get - " + rightAscensionRate.ToString());
                return rightAscensionRate;
            }
            set
            {
                tl.LogMessage("RightAscensionRate Set", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("RightAscensionRate", true);
            }
        }

        public void SetPark()
        {
            tl.LogMessage("SetPark", "Not implemented");
            throw new ASCOM.MethodNotImplementedException("SetPark");
        }

        public PierSide SideOfPier
        {
            get
            {
                tl.LogMessage("SideOfPier Get", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("SideOfPier", false);
            }
            set
            {
                tl.LogMessage("SideOfPier Set", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("SideOfPier", true);
            }
        }

	    public double SiderealTime
	    {
	        get
	        {
                double siderealTime = (18.697374558 + 24.065709824419081 * (utilities.DateLocalToJulian(DateTime.Now) - 2451545.0)) % 24.0;
                tl.LogMessage("SiderealTime", "Get - " + siderealTime.ToString());
                return siderealTime;
	        }
	    }

        public double SiteElevation
        {
            get
            {
                tl.LogMessage("SiteElevation Get", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("SiteElevation", false);
            }
            set
            {
                tl.LogMessage("SiteElevation Set", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("SiteElevation", true);
            }
        }

	    public double SiteLatitude
	    {
	        get
	        {
                tl.LogMessage("SiteLatitude Get", "Implemented");
                return 50.811819;
	        }
	        set
	        {
                //manually input position latitude
                tl.LogMessage("SiteLatitude Set", "Implemented");                
	        }
	    }

	    public double SiteLongitude
	    {
	        get
	        {
                tl.LogMessage("SiteLongitude Get", "Implemented");
                return 19.08339275448795;
	        }
	        set
	        {
                tl.LogMessage("SiteLongitude Set", "Implemented");
                //manually input position latitude
	        }
	    }

        public short SlewSettleTime
        {
            get
            {
                tl.LogMessage("SlewSettleTime Get", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("SlewSettleTime", false);
            }
            set
            {
                tl.LogMessage("SlewSettleTime Set", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("SlewSettleTime", true);
            }
        }

        public void SlewToAltAz(double Azimuth, double Altitude)
        {
            tl.LogMessage("SlewToAltAz", "Not implemented");
            throw new ASCOM.MethodNotImplementedException("SlewToAltAz");
        }

        public void SlewToAltAzAsync(double Azimuth, double Altitude)
        {
            tl.LogMessage("SlewToAltAzAsync", "Not implemented");
            throw new ASCOM.MethodNotImplementedException("SlewToAltAzAsync");
        }

        public void SlewToCoordinates(double rightAscension, double declination)
        {
            tl.LogMessage("SlewToCoordinates", "RightAscension=" + rightAscension.ToString() + ", Declination=" + declination.ToString() + " (current position ra=" + this.RightAscension + ", dec=" + this.Declination);
            double rightAscensionDelta = rightAscension - this.RightAscension;
        }

        public void SlewToCoordinatesAsync(double rightAscension, double declination)
        {
            tl.LogMessage("SlewToCoordinatesAsync", "RightAscension=" + rightAscension.ToString() + ", Declination=" + declination.ToString() + " (current position ra=" + this.RightAscension + ", dec=" + this.Declination);
            
            byte[] spd_rqst = {0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x01, 0xF4};

            int spd = this.vkCommandSpeed(spd_rqst);

            tl.LogMessage("xxx", spd.ToString());
            double rightAscensionDelta = rightAscension - this.RightAscension;
        }

	    public void SlewToTarget()
	    {
	        tl.LogMessage("SlewToTarget", "Not implemented");
	        throw new ASCOM.MethodNotImplementedException("SlewToTarget");
	    }

	    public void SlewToTargetAsync()
	    {
	        tl.LogMessage("SlewToTargetAsync", "Not implemented");
	        throw new ASCOM.MethodNotImplementedException("SlewToTargetAsync");
	    }

	    public bool Slewing
	    {
	        get
	        {
	            tl.LogMessage("-vSlewing","p "+vk_parking.ToString()+" s "+vk_slewing.ToString()+" t "+ vk_traking.ToString());
	            return vk_slewing;
	        }
	    }

	    public void SyncToAltAz(double Azimuth, double Altitude)
	    {
	        tl.LogMessage("SyncToAltAz", "Not implemented");
	        throw new ASCOM.MethodNotImplementedException("SyncToAltAz");
	    }

	    public void SyncToCoordinates(double RightAscension, double Declination)
	    {
	        tl.LogMessage("SyncToCoordinates", "Not implemented");
	        throw new ASCOM.MethodNotImplementedException("SyncToCoordinates");
	    }

	    public void SyncToTarget()
	    {
	        tl.LogMessage("SyncToTarget", "Not implemented");
	        throw new ASCOM.MethodNotImplementedException("SyncToTarget");
	    }

	    public double TargetDeclination
	    {
	        get
	        {
	            tl.LogMessage("TargetDeclination Get", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("TargetDeclination", false);
	        }
	        set
	        {
	            tl.LogMessage("TargetDeclination Set", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("TargetDeclination", true);
	        }
	    }
		 
	    public double TargetRightAscension
	    {
	        get
	        {
	            tl.LogMessage("TargetRightAscension Get", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("TargetRightAscension", false);
	        }
	        set
	        {
	            tl.LogMessage("TargetRightAscension Set", "Not implemented");
	            throw new ASCOM.PropertyNotImplementedException("TargetRightAscension", true);
	        }
	    }

        public bool Tracking
        {
            get
            {
					tl.LogMessage("-vTracking","p "+vk_parking.ToString()+" s "+vk_slewing.ToString()+" t "+ vk_traking.ToString());
					return vk_traking;

            }
            set
            {
	            tl.LogMessage("vkTracking Set", value.ToString() );
               vk_traking = value;
            }
        }

        public DriveRates TrackingRate
        {
            get
            {
                var rate = TrackingRates[1];
                tl.LogMessage("vkTrackingRate Get", rate.ToString());
                return rate;
            }
            set
            {
                tl.LogMessage("TrackingRate Set", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("TrackingRate", true);
            }
        }

        public ITrackingRates TrackingRates
        {
            get
            {
                ITrackingRates trackingRates = new TrackingRates();
	             tl.LogMessage("TrackingRates1", "Get - ");
                foreach (DriveRates driveRate in trackingRates)
                {
	                tl.LogMessage("TrackingRates2", "Get - " + driveRate.ToString());
                }
                return trackingRates;
            }
        }

        public DateTime UTCDate
        {
            get
            {
                DateTime utcDate = DateTime.UtcNow;
	            tl.LogMessage("UTCDate", "Get - " + utcDate.ToString("O"));
                return utcDate;
            }
            set
            {
                tl.LogMessage("UTCDate Set", "Not implemented");
                throw new ASCOM.PropertyNotImplementedException("UTCDate", true);
            }
        }

        public void Unpark()
        {
            tl.LogMessage("-vUnpark","p "+vk_parking.ToString()+" s "+vk_slewing.ToString()+" t "+ vk_traking.ToString());
            vk_parking = false;
        }
        #endregion

        protected virtual void Dispose(bool disposing)
        {
            this.Connected = false;
            foreach (AxisController axisController in this.axisControllers)
            {
                axisController.Dispose();
            }
            this.deviceController.Dispose();
            // Clean up the tracelogger and util objects
            this.tl.Enabled = false;
            this.tl.Dispose();
            this.tl = null;
            this.utilities.Dispose();
            this.utilities = null;
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        #region unimplementable
        public ArrayList SupportedActions
        {
            get
            {
                tl.LogMessage("SupportedActions Get", "Returning Actions arrayList");            
                return actionsArrayList;
            }
        }

        public string Action(string actionName, string actionParameters)
        {
            throw new ASCOM.ActionNotImplementedException("Action " + actionName + " is not implemented by this driver");
        }

        #endregion

        #region Helpers

        /// Throws an exception if not connected to the hardware
        private void CheckConnected(string message)
        {
            if (!this.deviceController.Connected)
            {
                throw new ASCOM.NotConnectedException(message);
            }
        }

        /// Read the device configuration from the ASCOM Profile store
        internal void ReadProfile()
        {
            using (Profile driverProfile = new Profile())
            {
                driverProfile.DeviceType = "Telescope";
                traceState = ReadBoolFromProfile(driverProfile, "traceState", traceState);
                comPort = ReadStringFromProfile(driverProfile, "comPort", comPort);
                rightAscensionSideralRatePlus = ReadDoubleFromProfile(driverProfile, "rightAscensionSideralRatePlus", rightAscensionSideralRatePlus);
                rightAscensionSideralRateMinus = ReadDoubleFromProfile(driverProfile, "rightAscensionSideralRateMinus", rightAscensionSideralRateMinus);
                declinationSideralRatePlus = ReadDoubleFromProfile(driverProfile, "declinationSideralRatePlus", declinationSideralRatePlus);
                declinationSideralRateMinus = ReadDoubleFromProfile(driverProfile, "declinationSideralRateMinus", declinationSideralRateMinus);
            }
        }

        internal bool ReadBoolFromProfile(Profile driverProfile, String profileName, bool defaultValue)
        {
            return Convert.ToBoolean(ReadStringFromProfile(driverProfile, profileName, Convert.ToString(defaultValue)));
        }

        internal double ReadDoubleFromProfile(Profile driverProfile, String profileName, double defaultValue)
        {
            return Convert.ToDouble(ReadStringFromProfile(driverProfile, profileName, Convert.ToString(defaultValue)));
        }

        internal String ReadStringFromProfile(Profile driverProfile, String profileName, String defaultValue)
        {
            return driverProfile.GetValue(driverID, profileName, string.Empty, defaultValue);
        }

        /// Write the device configuration to the  ASCOM  Profile store
        internal void WriteProfile()
        {
            using (Profile driverProfile = new Profile())
            {
                driverProfile.DeviceType = "Telescope";
                driverProfile.WriteValue(driverID, "traceState", traceState.ToString());
                driverProfile.WriteValue(driverID, "comPort", comPort.ToString());
                driverProfile.WriteValue(driverID, "rightAscensionSideralRatePlus", rightAscensionSideralRatePlus.ToString());
                driverProfile.WriteValue(driverID, "rightAscensionSideralRateMinus", rightAscensionSideralRateMinus.ToString());
                driverProfile.WriteValue(driverID, "declinationSideralRatePlus", declinationSideralRatePlus.ToString());
                driverProfile.WriteValue(driverID, "declinationSideralRateMinus", declinationSideralRateMinus.ToString());
            }
        }

        internal Boolean Moving
        {
            get
            {
                //vk return axisControllers[(int)Axis.RA].Moving || axisControllers[(int)Axis.DEC].Moving;
                return axisControllers[(int)Axis.RA].Moving;
            }
        }

        #endregion

        #region ASCOM Registration

        private static void RegUnregASCOM(bool register)
        {
            using (var profile = new ASCOM.Utilities.Profile())
            {
                profile.DeviceType = "Telescope";
                if (register)
                {
                    profile.Register(driverID, driverDescription);
                }
                else
                {
                    profile.Unregister(driverID);
                }
            }
        }

        [ComRegisterFunction]
        public static void RegisterASCOM(Type t)
        {
            RegUnregASCOM(true);
        }

        [ComUnregisterFunction]
        public static void UnregisterASCOM(Type t)
        {
            RegUnregASCOM(false);
        }

        #endregion
    }
}

