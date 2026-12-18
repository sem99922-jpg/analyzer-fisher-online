using System.Text;
using FisherLogger;
using SharpPcap;
namespace Statistika;
public sealed class MainForm : Form
{
    private readonly ComboBox _adapter=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=540,Font=new("Segoe UI",10)};
    private readonly Button _start=new(){Text="▶  НАЧАТЬ СБОР",Width=170,Height=42,BackColor=Color.FromArgb(35,150,95),ForeColor=Color.White};
    private readonly Button _stop=new(){Text="■  ОСТАНОВИТЬ",Width=150,Height=42,BackColor=Color.FromArgb(210,75,75),ForeColor=Color.White,Enabled=false};
    private readonly Button _export=new(){Text="ЭКСПОРТ CSV",Width=135,Height=36,BackColor=Color.FromArgb(55,115,190),ForeColor=Color.White};
    private readonly Label _status=new(){Text="Готово к работе",AutoSize=true,Font=new("Segoe UI",10,FontStyle.Bold),ForeColor=Color.FromArgb(45,105,80)};
    private readonly Label _packets=new(){Text="Пакетов: 0",AutoSize=true,ForeColor=Color.FromArgb(75,85,100)};
    private readonly Label _counts=new(){Text="Уловов: 0     Поклёвок: 0",AutoSize=true,Font=new("Segoe UI",11,FontStyle.Bold),ForeColor=Color.FromArgb(35,65,95)};
    private readonly DataGridView _grid=new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,RowHeadersVisible=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,GridColor=Color.FromArgb(225,232,238),EnableHeadersVisualStyles=false};
    private readonly Store _store;
    private readonly PacketDeepParser _parser;
    private SeqTcpReassembler _tcp=new();
    private ILiveDevice? _device;
    private long _packetCount;
    private int _catchCount,_biteCount;
    private readonly object _parserLock=new();

    public MainForm()
    {
        Text="СТАТИСТИКА — Fisher Online";StartPosition=FormStartPosition.CenterScreen;Width=1380;Height=820;MinimumSize=new Size(1050,650);BackColor=Color.FromArgb(245,248,251);Font=new Font("Segoe UI",9.5f);
        _parser=new PacketDeepParser(Path.Combine(AppContext.BaseDirectory,"Data"));
        string app=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"STATISTIKA");
        _store=new Store(Path.Combine(app,"statistika.db"));
        BuildUi();LoadAdapters();LoadHistory();
        _parser.BiteInFullCatchDetected += HandleGameEvent;
        _parser.Diagnostics += message => { if (IsHandleCreated) BeginInvoke(new Action(() => _status.Text = message)); };
        _start.Click+=(_,_)=>StartCapture();_stop.Click+=(_,_)=>StopCapture();_export.Click+=(_,_)=>ExportCsv();FormClosing+=(_,_)=>StopCapture();
    }
    private void BuildUi()
    {
        var header=new Panel{Dock=DockStyle.Top,Height=155,BackColor=Color.FromArgb(231,241,249),Padding=new Padding(20,12,20,10)};
        var title=new Label{Text="СТАТИСТИКА",AutoSize=true,Font=new Font("Segoe UI",23,FontStyle.Bold),ForeColor=Color.FromArgb(30,65,95),Location=new Point(20,8)};
        var subtitle=new Label{Text="Журнал рыбалки Fisher Online • уловы, поклёвки, наживка и координаты",AutoSize=true,Font=new Font("Segoe UI",10),ForeColor=Color.FromArgb(75,95,115),Location=new Point(23,54)};
        var controls=new FlowLayoutPanel{Location=new Point(20,91),Height=48,Width=ClientSize.Width-40,Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top,WrapContents=false,BackColor=Color.Transparent};
        controls.Controls.Add(_adapter);controls.Controls.Add(_start);controls.Controls.Add(_stop);controls.Controls.Add(_status);controls.Controls.Add(_packets);
        header.Controls.Add(title);header.Controls.Add(subtitle);header.Controls.Add(controls);
        _grid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(218,231,242);_grid.ColumnHeadersDefaultCellStyle.ForeColor=Color.FromArgb(35,60,82);_grid.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",9.5f,FontStyle.Bold);_grid.ColumnHeadersHeight=38;_grid.RowTemplate.Height=31;_grid.DefaultCellStyle.Font=new Font("Segoe UI",9.5f);_grid.DefaultCellStyle.ForeColor=Color.FromArgb(35,45,55);_grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(210,232,247);_grid.DefaultCellStyle.SelectionForeColor=Color.FromArgb(20,45,65);_grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(247,250,252);
        _grid.Columns.Add("At","Дата / время");_grid.Columns.Add("Location","Локация");_grid.Columns.Add("Fish","Рыба");_grid.Columns.Add("Bait","Наживка / приманка");_grid.Columns.Add("Type","Событие");_grid.Columns.Add("Coords","Координаты");_grid.Columns.Add("Weight","Вес, г");
        _grid.Columns[0].FillWeight=115;_grid.Columns[1].FillWeight=120;_grid.Columns[2].FillWeight=115;_grid.Columns[3].FillWeight=140;_grid.Columns[4].FillWeight=105;_grid.Columns[5].FillWeight=145;_grid.Columns[6].FillWeight=65;
        var footer=new Panel{Dock=DockStyle.Bottom,Height=58,BackColor=Color.FromArgb(235,242,247),Padding=new Padding(18,10,18,8)};
        _counts.Location=new Point(20,17);_export.Location=new Point(footer.Width-155,10);_export.Anchor=AnchorStyles.Right|AnchorStyles.Top;footer.Controls.Add(_counts);footer.Controls.Add(_export);
        Controls.Add(_grid);Controls.Add(footer);Controls.Add(header);StyleButton(_start);StyleButton(_stop);StyleButton(_export);
    }
    private static void StyleButton(Button b){b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.Font=new Font("Segoe UI",9.5f,FontStyle.Bold);b.Cursor=Cursors.Hand;}
    private void LoadAdapters()
    {
        try{_adapter.Items.Clear();foreach(var d in CaptureDeviceList.Instance)_adapter.Items.Add(d);if(_adapter.Items.Count>0)_adapter.SelectedIndex=0;else SetStatus("Npcap не нашёл сетевые адаптеры",true);}
        catch(Exception ex){SetStatus("Ошибка Npcap: "+ex.Message,true);}
    }
    private void StartCapture()
    {
        if(_adapter.SelectedItem is not ILiveDevice dev){MessageBox.Show("Выбери сетевой адаптер.","СТАТИСТИКА");return;}
        try{_parser.Reset();_tcp=new SeqTcpReassembler();_device=dev;dev.OnPacketArrival+=PacketArrived;dev.Open(DeviceModes.Promiscuous,1000);try{dev.Filter="tcp port 9205";}catch{}dev.StartCapture();_adapter.Enabled=false;_start.Enabled=false;_stop.Enabled=true;Interlocked.Exchange(ref _packetCount,0);SetStatus("Сбор запущен — жду игровые события",false);UpdatePacketLabel();}
        catch(Exception ex){StopCapture();MessageBox.Show("Не удалось открыть адаптер. Проверь Npcap и запуск от имени администратора.\n\n"+ex.Message,"Ошибка запуска",MessageBoxButtons.OK,MessageBoxIcon.Error);}
    }
    private void StopCapture()
    {
        try{if(_device!=null){_device.OnPacketArrival-=PacketArrived;_device.StopCapture();_device.Close();}}catch{} _device=null;
        if(!IsDisposed){_adapter.Enabled=true;_start.Enabled=true;_stop.Enabled=false;SetStatus("Сбор остановлен",false);}
    }
    private void PacketArrived(object sender,PacketCapture e)
    {
        try
        {
            var packet=e.GetPacket();Interlocked.Increment(ref _packetCount);
            var seg=TcpFrameReader.Read(packet.Data,DateTime.Now);
            if(seg!=null)foreach(var chunk in _tcp.Feed(seg))
            {
                IReadOnlyList<PacketDeepParser.DeepCatchData> events;
                lock(_parserLock)events=_parser.ParseFrames(chunk.Frame,seg.Timestamp);
                foreach(var ev in events)HandleGameEvent(ev);
            }
            if(Interlocked.Read(ref _packetCount)%100==0&&IsHandleCreated)BeginInvoke(new Action(UpdatePacketLabel));
        }catch{}
    }
    private void HandleGameEvent(PacketDeepParser.DeepCatchData ev)
    {
        string type=ev.MessageType switch{"FULL_CATCH" or "CATCH_SUMMARY"=>"Улов","BITE_1120" or "EARLY_BITE_1120"=>"Поклёвка","EMPTY_BITE_1122"=>"Поклёвка без улова","HOOK_1125"=>"Подсечка",_=>""};
        if(type.Length==0)return;
        string fish=ev.FishName??_parser.GetFish(ev.FishLangId)?.Name??(ev.FishLangId.HasValue?$"Рыба ID {ev.FishLangId}":"Не определена");
        string bait=ev.BaitName??"";uint? baitItemId=ev.BaitId;
        if(!baitItemId.HasValue&&ev.BaitUid.HasValue&&_parser.UidToItemId.TryGetValue(ev.BaitUid.Value,out uint mappedItemId))baitItemId=mappedItemId;
        if(string.IsNullOrWhiteSpace(bait)&&baitItemId.HasValue)bait=_parser.GetItem(baitItemId)?.Name??$"Предмет ID {baitItemId}";
        if(string.IsNullOrWhiteSpace(bait)&&ev.BaitUid.HasValue)bait=$"UID {ev.BaitUid}";if(string.IsNullOrWhiteSpace(bait))bait="Не определена";
        string location=_parser.GetLocation(ev.LocationId)?.Name??(ev.LocationId.HasValue?$"Локация ID {ev.LocationId}":"Не определена");
        string coords=ev.CastX.HasValue&&ev.CastY.HasValue?$"X {ev.CastX:0.##}; Y {ev.CastY:0.##}":ev.PlayerX.HasValue&&ev.PlayerY.HasValue?$"X {ev.PlayerX:0.##}; Y {ev.PlayerY:0.##}":"Не определены";
        int weight=(int)Math.Min((uint)int.MaxValue,ev.Weight??0);
        string key=ev.SourceIdentity??$"{ev.MessageType}|{ev.Timestamp:O}|{ev.RodIndex}|{ev.FishLangId}|{weight}";
        var row=new LogRow(key,ev.Timestamp,location,fish,bait,type,coords,weight,ev.MessageType);
        if(!_store.Add(row))return;
        BeginInvoke(new Action(()=>{AddRow(row);if(type=="Улов")_catchCount++;else _biteCount++;_counts.Text=$"Уловов: {_catchCount}     Поклёвок: {_biteCount}";}));
    }
    private void AddRow(LogRow r)=>_grid.Rows.Insert(0,r.At.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss"),r.Location,r.Fish,r.Bait,r.EventType,r.Coordinates,r.WeightGrams>0?r.WeightGrams.ToString():"—");
    private void LoadHistory(){var all=_store.GetAll();foreach(var r in all)AddRow(r);_catchCount=all.Count(x=>x.EventType=="Улов");_biteCount=all.Count-_catchCount;_counts.Text=$"Уловов: {_catchCount}     Поклёвок: {_biteCount}";}
    private void UpdatePacketLabel()=>_packets.Text="Пакетов: "+Interlocked.Read(ref _packetCount);
    private void SetStatus(string s,bool error){if(InvokeRequired){BeginInvoke(new Action(()=>SetStatus(s,error)));return;}_status.Text=s;_status.ForeColor=error?Color.Firebrick:Color.FromArgb(45,105,80);}
    private void ExportCsv()
    {
        using var dlg=new SaveFileDialog{Filter="CSV (*.csv)|*.csv",FileName="statistika_fisher_online.csv"};if(dlg.ShowDialog()!=DialogResult.OK)return;
        var sb=new StringBuilder("Дата;Локация;Рыба;Наживка;Событие;Координаты;Вес_г;Источник\r\n");
        foreach(var r in _store.GetAll())sb.AppendLine(string.Join(";",new[]{r.At.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss"),r.Location,r.Fish,r.Bait,r.EventType,r.Coordinates,r.WeightGrams.ToString(),r.Evidence}.Select(Escape)));
        File.WriteAllText(dlg.FileName,"\uFEFF"+sb,Encoding.UTF8);MessageBox.Show("История сохранена в CSV.","СТАТИСТИКА",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    private static string Escape(string s)=>"\""+s.Replace("\"","\"\"")+"\"";
}