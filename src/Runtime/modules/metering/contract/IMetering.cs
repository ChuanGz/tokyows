namespace TokyoWS.Runtime.Modules.Metering.Contract;

public interface IMetering
{
    string NextCallRef(string scopeId);
}
