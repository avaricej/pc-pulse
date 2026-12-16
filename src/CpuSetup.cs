using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Pulse
{
    sealed partial class PanelForm
    {
        ActionButton cpuEnable;
        volatile CpuChannel cpuChannel;
        readonly bool elevated = CpuChannel.Elevated;
        bool settingUp, rebootPending, showCpuAction;
        bool MayEnableCpu => !test && !settingUp && !closing && !noLibre && !paused && !rebootPending &&
            (cpuChannel == null || cpuChannel.Closed) && CpuChannel.Available(last?.CpuState, elevated);

        void UpdateCpuButton()
        {
            showCpuAction = (MayEnableCpu || settingUp) && last != null &&
                last.CpuT < 0 && last.CoreT < 0 && !paused;
            cpuEnable.Visible = showCpuAction;
            cpuEnable.Enabled = !settingUp;
            cpuEnable.Text = settingUp ? "Подключение…" : "Включить датчик";
        }

        void DisconnectCpu()
        {
            var old = cpuChannel;
            cpuChannel = null;
            old?.Dispose();
        }

        void EnableCpu() => ShowCpuDialog(null);
        async void ShowCpuDialog(string readings)
        {
            if (!MayEnableCpu) return;
            settingUp = true;
            try
            {
                string status = CpuMonitor.DriverStatus();
                bool install = status == "driver_missing";
                if (status != null && !install) return;
                if (readings != null)
                {
                    var question = install ? "Перейти к установке PawnIO?" : "Перейти к настройке доступа к CPU?";
                    if (MessageBox.Show(this, readings + "\n\n" + question, "Датчики и журнал",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        return;
                }
                using (var dlg = CpuSetup.Prompt(install, elevated, scale))
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (paused || closing || last?.CpuState == "active") return;
                UpdateCpuButton();
                if (install)
                {
                    Note("SENSOR", "Проверка и установка PawnIO", teal);
                    var code = await Task.Run(() => PawnInstaller.Install(() => done.WaitOne(0) || suspended));
                    if (closing) return;
                    if (code == 1223) { Cancelled(); return; }
                    if (code == 3010)
                    {
                        rebootPending = true;
                        Note("SENSOR", "PawnIO требует перезагрузки", orange);
                        MessageBox.Show(this, "Драйверу нужна перезагрузка Windows. Сохраните работу и перезагрузите ПК в удобное время.", "PC Pulse");
                        return;
                    }
                    if (code != 0) throw new IOException("Установщик PawnIO вернул код " + code + ".");
                    if (CpuMonitor.DriverStatus() != null)
                        throw new IOException("После установки Windows пока не обнаружила PawnIO. Проверьте состояние драйвера.");
                    Note("SENSOR", "Драйвер PawnIO установлен", teal);
                }
                // The regular worker will retry by itself when it already has access.
                if (elevated || paused || closing || last?.CpuState == "active") return;
                if (CpuMonitor.DriverStatus() != null)
                    throw new IOException("Драйвер больше не доступен. Откройте «Датчики» ещё раз.");
                DisconnectCpu();
                var link = new CpuChannel();
                cpuChannel = link;
                string exe = Application.ExecutablePath;
                await Task.Run(() => link.Start(exe));
                if (closing || paused || cpuChannel != link) { link.Dispose(); return; }
                Note("SENSOR", "Ожидание данных CPU", teal);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { Cancelled(); }
            catch (OperationCanceledException) { Cancelled(); }
            catch (Exception ex)
            {
                DisconnectCpu();
                if (!closing)
                {
                    Note("SENSOR", "Датчик не подключён", orange);
                    MessageBox.Show(this, ex.Message + "\n\nЗапись остальных показателей не прерывается.",
                        "Датчик CPU", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            finally
            {
                settingUp = false;
                if (!closing) UpdateCpuButton();
            }
        }

        void Cancelled()
        {
            DisconnectCpu();
            if (!closing) Note("SENSOR", "Подключение отменено", muted);
        }
    }

    static class CpuSetup
    {
        public static Form Prompt(bool install, bool elevated, float scale)
        {
            int px(int n) => (int)Math.Round(n * scale);
            var form = new Form
            {
                Text = "PC Pulse   •   Датчик процессора",
                BackColor = Art.C("F2F5F9"),
                FormBorderStyle = FormBorderStyle.FixedDialog,
                AutoScaleMode = AutoScaleMode.None, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, ShowIcon = false, StartPosition = FormStartPosition.CenterParent,
                ClientSize = new Size(px(492), px(install ? 277 : 242))
            };
            var title = new Label
            {
                Text = install ? "Установить драйвер PawnIO?" : "Разрешить чтение CPU?",
                ForeColor = Art.C("162C47"),
                Font = new Font("Segoe UI", px(21), FontStyle.Bold, GraphicsUnit.Pixel),
                Bounds = new Rectangle(px(24), px(19), px(450), px(37))
            };
            string why = install ?
                "PC Pulse скачает PawnIO 2.2.0 с GitHub разработчика, проверит подпись и установит драйвер для Windows." :
                "Драйвер PawnIO уже установлен. Повторная установка не требуется.";
            string permission = elevated ? "Опрос возобновится автоматически в течение 30 секунд." :
                (install ? "Подтвердите в Windows установку и запуск " : "Разрешите Windows запустить с правами администратора ") +
                (install ? "отдельного процесса PC Pulse" : "отдельный процесс PC Pulse") +
                " для чтения датчиков CPU. Он закроется при паузе или выходе.";
            var body = new Label
            {
                Text = why + "\n\n" + permission,
                Font = new Font("Segoe UI", px(15), FontStyle.Regular, GraphicsUnit.Pixel),
                ForeColor = Art.C("395371"), Bounds = new Rectangle(px(24), px(60), px(444), form.ClientSize.Height - px(130))
            };
            int textHeight = TextRenderer.MeasureText(body.Text, body.Font,
                new Size(body.Width, int.MaxValue), TextFormatFlags.WordBreak).Height + px(5);
            body.Height = textHeight;
            form.ClientSize = new Size(px(492), body.Bottom + px(78));
            var ok = new ActionButton(install ? "Установить" : "Дать доступ", "087664",
                install ? Symbol.Download : Symbol.Sensors) { UiScale = scale };
            var cancel = new ActionButton("Отмена", "FFFFFF", Symbol.Stop) { UiScale = scale };
            ok.SetBounds(px(307), form.ClientSize.Height - px(58), px(161), px(38));
            cancel.SetBounds(px(169), form.ClientSize.Height - px(58), px(128), px(38));
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            form.Controls.AddRange(new Control[] { title, body, cancel, ok });
            form.CancelButton = cancel;
            form.ActiveControl = cancel;
            return form;
        }
    }
}
