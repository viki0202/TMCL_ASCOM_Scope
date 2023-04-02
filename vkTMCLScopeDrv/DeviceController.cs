using ASCOM.Utilities;
using System;
using System.Collections;
using System.Collections.Generic;

namespace ASCOM.vkTMCLScope
{
    /// Hardware communication is implemented here.
    class DeviceController : IDisposable
    {
        private TraceLogger traceLogger;

        /// Serial connection to the device
        private Serial serialConnection = new Serial();

        /// Whether the device is connected or not
        private Boolean connected;

        public DeviceController()
        {
            traceLogger = new TraceLogger("", "vkTMCLScope DeviceController");
            traceLogger.Enabled = true;
            connected = false;
        }

        /// Connect to the TMCL with the given com port.
        public void Connect(String comPort)
        {
            traceLogger.LogMessage("Connected Set", "Connecting to port " + comPort);
            serialConnection.PortName = comPort;
            //57.6k
            serialConnection.Speed = SerialSpeed.ps57600;
            //No parity
            serialConnection.Parity = SerialParity.None;
            //Stop bit one
            serialConnection.StopBits = SerialStopBits.One;
            serialConnection.DataBits = 8;
            //Timeout, initial message can take up to 5 seconds while the arduino initializes
            serialConnection.ReceiveTimeout = 5;
            serialConnection.Connected = true;
            this.connected = serialConnection.Connected;

            //The arduino will send "INITIALIZED" by itself once it is ready (can take several seconds)
            //vk String initialMessage = ReadResponse();
            //Reset device and light up the LED
            /* vk
            this.connected = CommandBool("CONNECT");
            if (!this.connected)
            {
                //close serial connection when it failed
                serialConnection.Connected = false;
            }
            */
        }

        /// Disconnect from the arduino
        public void Disconnect()
        {
            //Tell bye-bye to the device
            //vk CommandBool("DISCONNECT");
            this.connected = false;
            traceLogger.LogMessage("Connected Set", "Disconnecting");
            serialConnection.Connected = false;
        }

        /// Return true when connected
        public bool Connected
        {
            get
            {
                traceLogger.LogMessage("Ctrl Connected Get", connected.ToString());
                return this.connected;
            }
        }

        public byte[] ComputeAdditionChecksum(byte[] data)
        {
            var buffer = new List<byte>();
            byte sum = 0;
            unchecked // Let overflow occur without exceptions
            {
                foreach (byte b in data)
                {
                    buffer.Add(b);
                    sum += b;
                }
            }
            buffer.Add(sum);
            return data = buffer.ToArray();
        }

        public string vkCommandVersion(byte[] cmd_ba)
        {
            byte[] cmdc_ba = new byte[10];
            byte[] resp_ba = new byte[10];
            cmdc_ba = ComputeAdditionChecksum(cmd_ba);
            traceLogger.LogMessage("vkCommandVersion",BitConverter.ToString(cmdc_ba));
            serialConnection.TransmitBinary(cmdc_ba);
            resp_ba = serialConnection.ReceiveCountedBinary(9);
            traceLogger.LogMessage("vkCResponse",BitConverter.ToString(resp_ba));
            return "v " + resp_ba[6] + "." + resp_ba[7];
        }

        public int vkCommandSpeed(byte[] cmd_ba)
        {
            byte[] cmdc_ba = new byte[10];
            byte[] resp_ba = new byte[10];
            cmdc_ba = ComputeAdditionChecksum(cmd_ba);
            traceLogger.LogMessage("vkCommandSpeed",BitConverter.ToString(cmdc_ba));
            serialConnection.TransmitBinary(cmdc_ba);
            resp_ba = serialConnection.ReceiveCountedBinary(9);
            traceLogger.LogMessage("vkCResponse",BitConverter.ToString(resp_ba));
            return 256 * resp_ba[6] + resp_ba[7];
        }

        /// Send the given command to the device.
        public bool CommandBool(string command)
        {
            string ret = CommandString(command);
            //Successful commands should return OK
            return ret.Equals("OK");
        }

        /// Send the given command to the device.
        public string CommandString(string command)
        {
            traceLogger.LogMessage("CommandString", "Sending command " + command);
            //All commands from and to the arduino ends with #
            serialConnection.Transmit(command + "#");
            return ReadResponse();
        }

        /// Read a response from the arduino and returns it
        private String ReadResponse()
        {
            traceLogger.LogMessage("ReadResponse", "Reading response");
            String response = serialConnection.ReceiveTerminated("#");
            response = response.Replace("#", "").Replace("\r", "").Replace("\n", "");
            traceLogger.LogMessage("ReadResponse", "Received response " + response);
            return response;
        }

        /// Tell the hardware to start / stop moving on the given axis.
        /// If the given orientation is null, the movement will stop.
        public void Move(Axis axis, Orientation? orientation)
        {
            //Do nothing if not connected
            if (!this.Connected)
            {
                return;
            }
            String axisName = axis.ToString();
            if (orientation == null)
            {

                //Stops the movement for the axis
                //vk this.CommandBool(axisName + "0");
                byte[] stp_rqst = {0x01, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00};
                this.vkCommandSpeed(stp_rqst);
            }
            else
            {
                //String sign = (Orientation)orientation == Orientation.PLUS ? "+" : "-";
                //vk this.CommandBool(axisName + sign);
                if((Orientation)orientation == Orientation.PLUS)
                {
                    byte[] spd_rqst = {0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x03, 0xF4};
                    vkCommandSpeed(spd_rqst);

                }
                else
                {
                    byte[] spd_rqst = {0x01, 0x02, 0x00, 0x00, 0x00, 0x00, 0x03, 0x56}; //342 pps
                    vkCommandSpeed(spd_rqst);
                }
                
            }
        }

        public void Dispose()
        {
            traceLogger.Enabled = false;
            traceLogger.Dispose();
            traceLogger = null;
            serialConnection.Dispose();
        }
    }
}

