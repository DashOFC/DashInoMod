using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace DashInoMod
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("Among Us.exe")]
    public class DashInoModPlugin : BasePlugin
    {
        public const string PluginGuid = "com.dash.dashinomod";
        public const string PluginName = "DashInoMod";
        public const string PluginVersion = "1.0.0";

        public static bool ModAtivo = false;
        public static bool ChatVidenteBloqueado = true;
        public static byte VidentePlayerId = byte.MaxValue;
        public static bool VidenteDespertou = false;

        public const float KillCooldownVidente = 20f;

        public static float TempoRestanteCreditoVolkmann = 0f;
        public static string TextoAvisoSabotagem = "";
        public static float TempoAvisoSabotagem = 0f;
        public static float TempoCooldownLocal = 0f;

        public const byte CustomRpcId = 211;

        public override void Load()
        {
            var harmony = new Harmony(PluginGuid);
            harmony.PatchAll();
            Log.LogInfo("DashInoMod v1.0.0 carregado!");
        }

        public static void ResetarEstadoPartida()
        {
            VidentePlayerId = byte.MaxValue;
            VidenteDespertou = false;
            TempoCooldownLocal = 0f;
            TextoAvisoSabotagem = "";
            TempoAvisoSabotagem = 0f;
        }

        public static bool EhHostLocal()
        {
            var clientType = AccessTools.TypeByName("AmongUsClient");
            var instance = GetStaticOrProp(clientType, "Instance");
            if (instance == null) return false;

            var amHostProp = AccessTools.Property(clientType, "AmHost") ?? AccessTools.Field(clientType, "AmHost");
            return amHostProp != null && Convert.ToBoolean(amHostProp.GetValue(instance));
        }

        public static byte ObterIdJogadorLocal()
        {
            var pcType = AccessTools.TypeByName("PlayerControl");
            var localPlayer = GetStaticOrProp(pcType, "LocalPlayer");
            if (localPlayer == null) return byte.MaxValue;

            var idProp = AccessTools.Property(pcType, "PlayerId") ?? AccessTools.Field(pcType, "PlayerId");
            return idProp != null ? Convert.ToByte(idProp.GetValue(localPlayer)) : byte.MaxValue;
        }

        public static bool SouOVidenteLocal()
        {
            byte localId = ObterIdJogadorLocal();
            return ModAtivo && VidentePlayerId != byte.MaxValue && localId == VidentePlayerId;
        }

        public static bool VidenteEstaAtivoComPoderes()
        {
            return ModAtivo && VidentePlayerId != byte.MaxValue && VidenteDespertou;
        }

        public static void AlternarModino()
        {
            if (!EhHostLocal()) return;

            ModAtivo = !ModAtivo;
            if (!ModAtivo)
            {
                ResetarEstadoPartida();
            }

            EnviarEstadoParaTodos();

            string msg = ModAtivo
                ? "[DashInoMod] Modo <color=#9B59B6><b>VIDENTE</b></color>: <color=#00FF88><b>ATIVADO</b></color>"
                : "[DashInoMod] Modo <color=#9B59B6><b>VIDENTE</b></color>: <color=#FF4444><b>DESATIVADO</b></color>";

            EnviarMensagemGlobalOuLocal(msg);
        }

        public static void AlternarBlock()
        {
            if (!EhHostLocal()) return;

            ChatVidenteBloqueado = !ChatVidenteBloqueado;
            EnviarEstadoParaTodos();

            string msg = ChatVidenteBloqueado
                ? "[DashInoMod] Chat do <color=#9B59B6><b>VIDENTE</b></color>: <color=#FF4444><b>BLOQUEADO</b></color>"
                : "[DashInoMod] Chat do <color=#9B59B6><b>VIDENTE</b></color>: <color=#00FF88><b>DESBLOQUEADO</b></color>";

            EnviarMensagemGlobalOuLocal(msg);
        }

        public static void SortearVidenteComoHost()
        {
            if (!EhHostLocal() || !ModAtivo) return;

            ResetarEstadoPartida();

            var allPlayers = GetAllPlayerControls();
            var candidatos = new List<byte>();

            foreach (var pc in allPlayers)
            {
                if (pc == null) continue;

                byte pid = GetPlayerId(pc);
                if (pid == byte.MaxValue) continue;

                if (IsImpostorPlayer(pc) || IsNeutralPlayer(pc) || IsLazyPlayer(pc))
                {
                    continue;
                }

                candidatos.Add(pid);
            }

            if (candidatos.Count > 0)
            {
                var rng = new Random();
                VidentePlayerId = candidatos[rng.Next(candidatos.Count)];
            }

            EnviarEstadoParaTodos();
        }

        public static void NotificarDespertarVidente()
        {
            if (VidenteDespertou || !ModAtivo || VidentePlayerId == byte.MaxValue) return;

            VidenteDespertou = true;
            TempoCooldownLocal = KillCooldownVidente;
            EnviarEstadoParaTodos();

            string nomeVidente = ObterNomePorId(VidentePlayerId) ?? "Um tripulante";
            EnviarMensagemGlobalOuLocal(
                $"<color=#9B59B6><b>[VIDENTE]</b></color> <b>{nomeVidente}</b> completou todas as tasks e despertou como <color=#9B59B6><b>VIDENTE</b></color>!"
            );
        }

        public static void EnviarEstadoParaTodos()
        {
            try
            {
                var pcType = AccessTools.TypeByName("PlayerControl");
                var localPlayer = GetStaticOrProp(pcType, "LocalPlayer");
                if (localPlayer == null) return;

                var clientType = AccessTools.TypeByName("AmongUsClient");
                var clientInstance = GetStaticOrProp(clientType, "Instance");
                if (clientInstance == null) return;

                var startRpc = AccessTools.Method(clientType, "StartRpcImmediately");
                var finishRpc = AccessTools.Method(clientType, "FinishRpcImmediately");
                if (startRpc == null || finishRpc == null) return;

                var netIdProp = AccessTools.Property(pcType, "NetId") ?? AccessTools.Field(pcType, "NetId");
                if (netIdProp == null) return;

                uint netId = Convert.ToUInt32(netIdProp.GetValue(localPlayer));
                var writer = startRpc.Invoke(clientInstance, new object[] { netId, CustomRpcId, 1, -1 });
                if (writer == null) return;

                var wType = writer.GetType();
                var writeBool = AccessTools.Method(wType, "Write", new[] { typeof(bool) });
                var writeByte = AccessTools.Method(wType, "Write", new[] { typeof(byte) });

                writeBool?.Invoke(writer, new object[] { ModAtivo });
                writeBool?.Invoke(writer, new object[] { ChatVidenteBloqueado });
                writeByte?.Invoke(writer, new object[] { VidentePlayerId });
                writeBool?.Invoke(writer, new object[] { VidenteDespertou });

                finishRpc.Invoke(clientInstance, new object[] { writer });
            }
            catch (Exception ex)
            {
                BepInEx.Logging.Logger.CreateLogSource(PluginName).LogError("Erro ao enviar RPC: " + ex.Message);
            }
        }

        public static void ReceberRpc(byte callId, object reader)
        {
            if (callId != CustomRpcId || reader == null) return;

            try
            {
                var rType = reader.GetType();
                var readBool = AccessTools.Method(rType, "ReadBoolean");
                var readByte = AccessTools.Method(rType, "ReadByte");

                if (readBool != null && readByte != null)
                {
                    ModAtivo = Convert.ToBoolean(readBool.Invoke(reader, null));
                    ChatVidenteBloqueado = Convert.ToBoolean(readBool.Invoke(reader, null));
                    VidentePlayerId = Convert.ToByte(readByte.Invoke(reader, null));
                    VidenteDespertou = Convert.ToBoolean(readBool.Invoke(reader, null));
                }
            }
            catch (Exception ex)
            {
                BepInEx.Logging.Logger.CreateLogSource(PluginName).LogError("Erro ao ler RPC: " + ex.Message);
            }
        }

        public static void EnviarMensagemGlobalOuLocal(string mensagem)
        {
            try
            {
                var pcType = AccessTools.TypeByName("PlayerControl");
                var localPlayer = GetStaticOrProp(pcType, "LocalPlayer");
                if (localPlayer == null) return;

                var rpcSendChat = AccessTools.Method(pcType, "RpcSendChat", new[] { typeof(string) });
                if (EhHostLocal() && rpcSendChat != null)
                {
                    rpcSendChat.Invoke(localPlayer, new object[] { mensagem });
                    return;
                }

                MostrarMensagemLocalChat(mensagem);
            }
            catch
            {
                MostrarMensagemLocalChat(mensagem);
            }
        }

        public static void MostrarMensagemLocalChat(string mensagem)
        {
            try
            {
                var hudType = AccessTools.TypeByName("HudManager");
                var hud = GetStaticOrProp(hudType, "Instance");
                if (hud == null) return;

                var chat = GetMember(hud, "Chat");
                if (chat == null) return;

                var pcType = AccessTools.TypeByName("PlayerControl");
                var localPlayer = GetStaticOrProp(pcType, "LocalPlayer");
                var addChat = AccessTools.Method(chat.GetType(), "AddChat");

                if (localPlayer != null && addChat != null)
                {
                    addChat.Invoke(chat, new object[] { localPlayer, mensagem, false });
                }
            }
            catch
            {
            }
        }

        public static void MostrarAvisoSabotagem(string texto)
        {
            TextoAvisoSabotagem = texto;
            TempoAvisoSabotagem = 2.5f;
        }

        public static List<object> GetAllPlayerControls()
        {
            var result = new List<object>();
            var pcType = AccessTools.TypeByName("PlayerControl");
            var listObj = GetStaticOrProp(pcType, "AllPlayerControls");
            if (listObj == null) return result;

            var countProp = AccessTools.Property(listObj.GetType(), "Count")
                ?? AccessTools.Field(listObj.GetType(), "Count");
            var itemProp = AccessTools.Property(listObj.GetType(), "Item");
            if (countProp == null || itemProp == null) return result;

            int count = Convert.ToInt32(countProp.GetValue(listObj));
            for (int i = 0; i < count; i++)
            {
                var item = itemProp.GetValue(listObj, new object[] { i });
                if (item != null) result.Add(item);
            }
            return result;
        }

        public static byte GetPlayerId(object playerControl)
        {
            if (playerControl == null) return byte.MaxValue;
            var val = GetMember(playerControl, "PlayerId");
            return val != null ? Convert.ToByte(val) : byte.MaxValue;
        }

        public static string ObterNomePorId(byte playerId)
        {
            foreach (var pc in GetAllPlayerControls())
            {
                if (GetPlayerId(pc) == playerId)
                {
                    var data = GetMember(pc, "Data");
                    var name = data != null ? GetMember(data, "PlayerName") : GetMember(pc, "name");
                    return name?.ToString();
                }
            }
            return null;
        }

        public static bool IsImpostorPlayer(object playerControl)
        {
            try
            {
                var data = GetMember(playerControl, "Data");
                if (data == null) return false;

                var isImp = GetMember(data, "IsImpostor");
                if (isImp != null && Convert.ToBoolean(isImp)) return true;

                var role = GetMember(data, "Role");
                if (role != null)
                {
                    var teamType = GetMember(role, "TeamType");
                    if (teamType != null && teamType.ToString().Contains("Impostor"))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static bool IsNeutralPlayer(object playerControl)
        {
            try
            {
                var data = GetMember(playerControl, "Data");
                var role = data != null ? GetMember(data, "Role") : null;
                if (role != null)
                {
                    string roleName = role.GetType().Name.ToLowerInvariant();
                    if (roleName.Contains("neutral") || roleName.Contains("jackal") ||
                        roleName.Contains("jester") || roleName.Contains("executioner"))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static bool IsLazyPlayer(object playerControl)
        {
            try
            {
                var data = GetMember(playerControl, "Data");
                var role = data != null ? GetMember(data, "Role") : null;
                if (role != null)
                {
                    string roleName = role.GetType().Name.ToLowerInvariant();
                    if (roleName.Contains("lazy") || roleName.Contains("preguic"))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static bool VerificarTodasTasksConcluidas()
        {
            try
            {
                var pcType = AccessTools.TypeByName("PlayerControl");
                var localPlayer = GetStaticOrProp(pcType, "LocalPlayer");
                if (localPlayer == null) return false;

                var tasksObj = GetMember(localPlayer, "myTasks");
                if (tasksObj == null) return false;

                var countProp = AccessTools.Property(tasksObj.GetType(), "Count")
                    ?? AccessTools.Field(tasksObj.GetType(), "Count");
                var itemProp = AccessTools.Property(tasksObj.GetType(), "Item");
                if (countProp == null || itemProp == null) return false;

                int count = Convert.ToInt32(countProp.GetValue(tasksObj));
                if (count == 0) return false;

                for (int i = 0; i < count; i++)
                {
                    var task = itemProp.GetValue(tasksObj, new object[] { i });
                    if (task == null) continue;

                    var isComplete = GetMember(task, "IsComplete");
                    if (isComplete != null && !Convert.ToBoolean(isComplete))
                    {
                        return false;
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static object GetStaticOrProp(Type type, string name)
        {
            if (type == null) return null;

            var property = AccessTools.Property(type, name);
            if (property != null) return property.GetValue(null);

            var field = AccessTools.Field(type, name);
            return field?.GetValue(null);
        }

        public static object GetMember(object instance, string name)
        {
            if (instance == null) return null;

            var type = instance.GetType();
            var property = AccessTools.Property(type, name);
            if (property != null) return property.GetValue(instance);

            var field = AccessTools.Field(type, name);
            return field?.GetValue(instance);
        }
    }

    [HarmonyPatch]
    public static class ChatCommandAndBlockPatch
    {
        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            var t = AccessTools.TypeByName("ChatController");
            return t != null ? AccessTools.Method(t, "SendChat") : null;
        }

        public static bool Prefix(object __instance)
        {
            try
            {
                var freeChat = DashInoModPlugin.GetMember(__instance, "freeChatField");
                string msg = null;

                if (freeChat != null)
                {
                    msg = DashInoModPlugin.GetMember(freeChat, "Text") as string;
                    if (string.IsNullOrWhiteSpace(msg))
                    {
                        var textArea = DashInoModPlugin.GetMember(freeChat, "textArea");
                        if (textArea != null)
                        {
                            msg = DashInoModPlugin.GetMember(textArea, "text") as string;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(msg)) return true;
                string texto = msg.Trim();

                if (texto.Equals("/modino", StringComparison.OrdinalIgnoreCase))
                {
                    if (DashInoModPlugin.EhHostLocal())
                    {
                        DashInoModPlugin.AlternarModino();
                    }
                    LimparCampoChat(freeChat);
                    return false;
                }

                if (texto.Equals("/block", StringComparison.OrdinalIgnoreCase))
                {
                    if (DashInoModPlugin.EhHostLocal())
                    {
                        DashInoModPlugin.AlternarBlock();
                    }
                    LimparCampoChat(freeChat);
                    return false;
                }

                if (DashInoModPlugin.SouOVidenteLocal() &&
                    DashInoModPlugin.VidenteEstaAtivoComPoderes() &&
                    DashInoModPlugin.ChatVidenteBloqueado)
                {
                    LimparCampoChat(freeChat);
                    return false;
                }
            }
            catch (Exception ex)
            {
                BepInEx.Logging.Logger.CreateLogSource(DashInoModPlugin.PluginName)
                    .LogError("Erro no chat patch: " + ex.Message);
            }

            return true;
        }

        private static void LimparCampoChat(object freeChat)
        {
            if (freeChat == null) return;

            var clear = AccessTools.Method(freeChat.GetType(), "Clear");
            if (clear != null)
            {
                clear.Invoke(freeChat, null);
                return;
            }

            var textArea = DashInoModPlugin.GetMember(freeChat, "textArea");
            if (textArea != null)
            {
                AccessTools.Method(textArea.GetType(), "Clear")?.Invoke(textArea, null);
            }
        }
    }

    [HarmonyPatch]
    public static class ApagarMensagemVidentePatch
    {
        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            var t = AccessTools.TypeByName("ChatController");
            if (t == null) return null;

            return AccessTools.GetDeclaredMethods(t).FirstOrDefault(m => m.Name == "AddChat");
        }

        public static void Postfix(object __instance, object[] __args)
        {
            try
            {
                if (!DashInoModPlugin.ModAtivo ||
                    DashInoModPlugin.VidentePlayerId == byte.MaxValue ||
                    !DashInoModPlugin.VidenteDespertou ||
                    !DashInoModPlugin.ChatVidenteBloqueado)
                {
                    return;
                }

                if (__args == null || __args.Length == 0 || __args[0] == null) return;

                byte senderId = DashInoModPlugin.GetPlayerId(__args[0]);
                if (senderId != DashInoModPlugin.VidentePlayerId) return;

                var chatPool = DashInoModPlugin.GetMember(__instance, "chatPool");
                if (chatPool == null) return;

                var poolType = chatPool.GetType();
                var activeMethod = AccessTools.Method(poolType, "DestroyAll");
                if (activeMethod != null)
                {
                    activeMethod.Invoke(chatPool, null);
                }
            }
            catch
            {
            }
        }
    }
}
