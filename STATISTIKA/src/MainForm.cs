using SharpPcap;
using System.Text;
namespace Statistika;
public sealed class MainForm : Form
{
    private readonly ComboBox _adapters=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=510};
    private readonly Button _start=new(){Text="НАЧАТЬ СБОР",Width=145,Height=38};
    private readonly Button _stop=new(){Text="ОСТАНОВИТЬ",Width=130,Height=38,Enabled=false};
    private readonly Label _status=new(){Text="Ожидание запуска",AutoSize=true};
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect};
    private readonly Label _summary=new(){AutoSize=true,Text="Записей: 0"};
    private readonly Store _store; private readonly GamePacketReader _reader;
    private ILiveDevice? _device; private int _packets;
    public MainForm()
    {
        Text="СТАТИСТИКА — Fisher Online"; Width=1320; Height=760; MinimumSize=new Size(1000,600); StartPosition=FormStartPosition.CenterScreen;
        var app=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"STATISTIKA"); Directory.CreateDirectory(app);
        var catalog=new LocalCatalog(Path.Combine(AppContext.BaseDirectory,"Data")); _store=new Store(Path.Combine(app,"statistika.db")); _reader=new GamePacketReader(catalog);
        _reader.BiteFound+=OnBite; _reader.Diagnostic+=s=>BeginInvoke(new Action(()=>_status.Text=s));
        var header=new Panel{Dock=DockStyle.Top,Height=122,Padding=new Padding(16),BackColor=Color.FromArgb(25,39,55)};
        var title=new Label{Text="СТАТИСТИКА",ForeColor=Color.White,Font=new Font("Segoe UI",22,FontStyle.Bold),AutoSize=true,Location=new Point(16,8)};
        var sub=new Label{Text="Журнал рыбалки Fisher Online • пассивный сбор игровых событий",ForeColor=Color.LightGray,AutoSize=true,Location=new Point(20,54)};
        var controls=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=45,WrapContents=false}; controls.Controls.Add(_adapters);controls.Controls.Add(_start);controls.Controls.Add(_stop);controls.Controls.Add(_status); header.Controls.Add(title);header.Controls.Add(sub);header.Controls.Add(controls);
        var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=48,Padding=new Padding(12)}; var export=new Button{Text="ЭКСПОРТ CSV",Width=130,Height=30}; export.Click+=(_,_)=>ExportCsv(); bottom.Controls.Add(_summary);bottom.Controls.Add(export);
        _grid.Columns.Add("At","Дата / время");_grid.Columns.Add("Location","Локация");_grid.Columns.Add("Fish","Рыба");_grid.Columns.Add("Bait","Наживка / приманка");_grid.Columns.Add("Kind","Тип");_grid.Columns.Add("Coords","Координаты");_grid.Columns.Add("Weight","Вес, г");
        Controls.Add(_grid);Controls.Add(bottom);Controls.Add(header);
        _start.Click+=(_,_)=>StartCapture();_stop.Click+=(_,_)=>StopCapture(); LoadAdapters(); LoadRows(); FormClosing+=(_,_)=>StopCapture();
    }
    private void LoadAdapters()
    {
        try{_adapters.Items.Clear();foreach(var d in CaptureDeviceList.Instance)_adapters.Items.Add(d);if(_adapters.Items.Count>0)_adapters.SelectedIndex=0;else _status.Text="Адаптеры не найдены — установи Npcap.";}
        catch(Exception ex){_status.Text="Npcap недоступен: "+ex.Message;}
    }
    private void StartCapture()
    {
        if(_adapters.SelectedItem is not ILiveDevice d){MessageBox.Show("Сначала выбери сетевой адаптер.");return;}
        try{_device=d;d.OnPacketArrival+=PacketArrived;d.Open(DeviceModes.Promiscuous,1000);d.StartCapture();_start.Enabled=false;_stop.Enabled=true;_adapters.Enabled=false;_status.Text="Сбор активен • пакетов: 0";}
        catch(Exception ex){_status.Text="Не удалось начать сбор";MessageBox.Show("Проверь установку Npcap. Программа запрашивает права администратора при запуске.\n\n"+ex.Message,"СТАТИСТИКА");StopCapture();}
    }
    private void StopCapture()
    {
        try{if(_device!=null){_device.OnPacketArrival-=PacketArrived;_device.StopCapture();_device.Close();}}catch{}
        _device=null;_start.Enabled=true;_stop.Enabled=false;_adapters.Enabled=true;
        if(IsHandleCreated)_status.Text="Сбор остановлен • пакетов: "+_packets;
    }
    private void PacketArrived(object sender,PacketCapture e)
    {
        try{var p=e.GetPacket();Interlocked.Increment(ref _packets);_reader.ProcessEthernet(p.Data,DateTime.Now);if(_packets%500==0)BeginInvoke(new Action(()=>_status.Text="Сбор активен • пакетов: "+_packets));}catch{}
    }
    private void OnBite(CatchRecord r)
    {
        try{_store.Add(r);BeginInvoke(new Action(()=>{AddRow(r);_summary.Text="Записей: "+_grid.Rows.Count;}));}
        catch(Exception ex){BeginInvoke(new Action(()=>_status.Text="Ошибка базы: "+ex.Message));}
    }
    private void AddRow(CatchRecord r)=>_grid.Rows.Insert(0,r.At.ToString("yyyy-MM-dd HH:mm:ss"),r.Location,r.Fish,r.Bait,r.BaitKind,r.Coordinates,r.WeightGrams);
    private void LoadRows(){foreach(var r in _store.GetAll())AddRow(r);_summary.Text="Записей: "+_grid.Rows.Count;}
    private void ExportCsv()
    {
        using var s=new SaveFileDialog{Filter="CSV (*.csv)|*.csv",FileName="statistika_fisher_online.csv"};if(s.ShowDialog()!=DialogResult.OK)return;
        var sb=new StringBuilder("Дата;Локация;Рыба;Наживка или приманка;Тип;Координаты;Вес_г\r\n");
        foreach(var r in _store.GetAll())sb.AppendLine(string.Join(";",new[]{r.At.ToString("yyyy-MM-dd HH:mm:ss"),r.Location,r.Fish,r.Bait,r.BaitKind,r.Coordinates,r.WeightGrams.ToString()}.Select(Escape)));
        File.WriteAllText(s.FileName,"\uFEFF"+sb,Encoding.UTF8);MessageBox.Show("Экспорт завершён.");
    }
    private static string Escape(string x)=>"\""+x.Replace("\"","\"\"")+"\"";
}