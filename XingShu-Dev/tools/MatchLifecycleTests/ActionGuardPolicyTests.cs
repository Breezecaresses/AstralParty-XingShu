using System;
using XingShuRuntime.Utilities;

class ActionGuardPolicyTests
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS " + name);
    }

    static void Main()
    {
        Check(
            ActionGuardPolicy.EvaluateKick(false, true, 1001, 1001, false, 10.0, 0.0) == KickEvaluationOutcome.ForwardOriginal,
            "disabled guard forwards original kick");

        Check(
            ActionGuardPolicy.EvaluateKick(true, false, 0, 1001, false, 10.0, 0.0) == KickEvaluationOutcome.ForwardOriginal,
            "lobby or non-battle forwards original kick");

        Check(
            ActionGuardPolicy.EvaluateKick(true, true, 1001, 1002, false, 10.0, 0.0) == KickEvaluationOutcome.IgnoreMismatchRoom,
            "mismatched room id is ignored cleanly");

        Check(
            ActionGuardPolicy.EvaluateKick(true, true, 1001, 1001, true, 10.0, 0.0) == KickEvaluationOutcome.IgnoreExitSignal,
            "explicit exit signal does not trigger blind reconnect");

        Check(
            ActionGuardPolicy.EvaluateKick(true, true, 1001, 1001, false, 10.5, 9.5) == KickEvaluationOutcome.CooldownBlocked,
            "duplicate kick within 2s real-time cooldown is suppressed");

        Check(
            ActionGuardPolicy.EvaluateKick(true, true, 1001, 1001, false, 12.1, 10.0) == KickEvaluationOutcome.TriggerReconnect,
            "valid battle kick after cooldown triggers reconnect");

        Check(
            ActionGuardPolicy.EvaluateKick(true, true, 1001, 0, false, 5.0, 0.0) == KickEvaluationOutcome.TriggerReconnect,
            "battle kick with omitted room id falls back to active room reconnect");

        Check(
            ActionGuardPolicy.EvaluateActionError(true, true, "错误命令号——11018\n动作不存在于预计表里", 20.0, 0.0) == ActionErrorGuardOutcome.SuppressAndResync,
            "battle 11018 action-not-in-predict dialog is suppressed and triggers resync");

        Check(
            ActionGuardPolicy.EvaluateActionError(true, true, "动作不存在于预计表里", 20.5, 20.0) == ActionErrorGuardOutcome.SuppressOnly,
            "duplicate 11018 within cooldown suppresses dialog without resync storm");

        Check(
            ActionGuardPolicy.EvaluateActionError(true, true, "错误命令号——11019", 25.0, 20.0) == ActionErrorGuardOutcome.SuppressAndResync,
            "battle 11019 action incorrect dialog after cooldown suppresses and resyncs");

        Check(
            ActionGuardPolicy.EvaluateActionError(false, true, "错误命令号——11018", 25.0, 0.0) == ActionErrorGuardOutcome.Ignore,
            "disabled guard ignores 11018 dialog");

        Check(
            ActionGuardPolicy.EvaluateActionError(true, false, "错误命令号——11018", 25.0, 0.0) == ActionErrorGuardOutcome.Ignore,
            "non-battle 11018 dialog is left untouched");

        Check(
            ActionGuardPolicy.EvaluateActionError(true, true, "确定要退出房间吗？", 25.0, 0.0) == ActionErrorGuardOutcome.Ignore,
            "unrelated confirmation dialog is never suppressed");
    }
}
