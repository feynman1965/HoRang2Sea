using DevExpress.ClipboardSource.SpreadsheetML;
using DevExpress.Data.Filtering;
using DevExpress.Diagram.Core;
using DevExpress.Mvvm;
using DevExpress.Utils.Extensions;
using DevExpress.Xpf.Diagram;
using DevExpress.XtraBars.Docking2010.Views.WindowsUI;
using DevExpress.XtraEditors.TextEditController.Win32;
using DevExpress.XtraRichEdit.Model;
using DevExpress.XtraScheduler;
using DevExpress.XtraSpreadsheet.Model;
using DynamicData;
using HoRang2Sea.Models;
using HoRang2Sea.Services;
using Microsoft.Win32;
using SciChart.Charting.Model.DataSeries;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Xml.Serialization;
using ColumnDefinition = HoRang2Sea.Models.ColumnDefinition;

namespace HoRang2Sea.ViewModels
{
    public partial class FishingBoatModuleViewModel : DocumentViewModel
    {
        public DatabaseDefinition Database { get; set; }
        public MainViewModel MainViewModel { get; set; }
        public ObservableCollection<ColumnDefinition> Data { get; set; }
        public ObservableCollection<OutputDefinition> OutputData { get; set; }

        public string PropertyImagePath
        {
            get { return GetValue<string>(); }
            set
            {
                if (SetValue(value))
                    RaisePropertiesChanged(PropertyImagePath);
            }
        }
        public BaseModel BaseMWModel
        {
            get { return GetValue<BaseModel>(); }
            set
            {
                SetValue(value);
                DeleteInVisibleData();

                // 차트 및 그리드 업데이트를 위한 이벤트 구독
                if (value != null)
                {
                    value.DataReceived += Udp_GridUpdate;
                    value.DataReceived += Udp_ChartUpdate;
                }
            }
        }




        // ----------- txt 관련----------

        private double[] _uploadedVelocityLines; //파일 라인 저장
        private string _lastDriveModePath;
        public ICommand UploadVelocityCommand { get; private set; }

        public ICommand RemoveTextCommand { get; private set; }

        public ICommand SelectLayoutCommand { get; private set; }

        // -------------------------------

        // -------- 기본 값 관련 ---------

        private int LinesLength = 4000000;
        private double maxVelocity = 1.0;   // 기본 프로파일 파일이 없을 때만 쓰는 예비 사다리꼴(속도 비율 0 ~ 1). 이전 100 은 범위 밖이었다
        private const string DefaultProfileFile = "FishingBoat_Step.txt";   // 프로파일을 고르지 않으면 이 기본 항해 프로파일을 쓴다(2026-10-05)
        private string ProfileSourceLabel => _lastDriveModePath != null ? System.IO.Path.GetFileName(_lastDriveModePath) : $"{DefaultProfileFile} (default)";

        // -------------------------------

        // -------- Layout 관련 프로퍼티 -------
        private int _designLayout = 0;
        public int DesignLayout
        {
            get => _designLayout;
            set
            {
                if (SetValue(ref _designLayout, value))
                {
                    UpdateLayoutVisibility();
                }
            }
        }

        private int _controlLayout = 0;
        public int ControlLayout
        {
            get => _controlLayout;
            set
            {
                if (SetValue(ref _controlLayout, value))
                {
                    UpdateLayoutVisibility();
                }
            }
        }

        // Layout Visibility 프로퍼티들
        public bool IsLayout_D0_C0_Visible => DesignLayout == 0 && ControlLayout == 0;
        public bool IsLayout_D0_C1_Visible => DesignLayout == 0 && ControlLayout == 1;
        public bool IsLayout_D1_C0_Visible => DesignLayout == 1 && ControlLayout == 0;
        public bool IsLayout_D1_C1_Visible => DesignLayout == 1 && ControlLayout == 1;

        public string CurrentLayoutName
        {
            get
            {
                if (DesignLayout == 0 && ControlLayout == 0) return "Base Layout (Parallel Cooling System - Fuel Efficient Mode)";
                if (DesignLayout == 0 && ControlLayout == 1) return "Control Layout (Parallel Cooling System - Power Priority Mode)";
                if (DesignLayout == 1 && ControlLayout == 0) return "Design Layout (Series Cooling System - Fuel Efficient Mode)";
                if (DesignLayout == 1 && ControlLayout == 1) return "Integrated Layout (Series Cooling System - Power Priority Mode)";
                return "Unknown";
            }
        }

        public System.Windows.Media.SolidColorBrush LayoutAccentColor
        {
            get
            {
                if (DesignLayout == 0 && ControlLayout == 0)
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 120, 140));
                if (DesignLayout == 0 && ControlLayout == 1)
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(80, 130, 100));
                if (DesignLayout == 1 && ControlLayout == 0)
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(120, 100, 130)); // Slate Purple — 레이아웃 창의 Design(보라)과 같은 계열(2026-10-06)
                if (DesignLayout == 1 && ControlLayout == 1)
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(140, 110, 80)); // Bronze — 레이아웃 창의 Integrated(주황)와 같은 계열
                return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 120, 140));
            }
        }

        public System.Windows.Media.SolidColorBrush LayoutBackgroundColor
        {
            get
            {
                if (DesignLayout == 0 && ControlLayout == 0)
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 246, 248));
                if (DesignLayout == 0 && ControlLayout == 1)
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(244, 247, 245));
                if (DesignLayout == 1 && ControlLayout == 0)
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(247, 246, 244));
                if (DesignLayout == 1 && ControlLayout == 1)
                    return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(246, 245, 248));
                return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 246, 248));
            }
        }

        private void UpdateLayoutVisibility()
        {
            MarkResultsChanged();   // 실행 뒤 레이아웃을 바꾸면 '다시 실행' 표시(12/21)
            RaisePropertyChanged(nameof(IsLayout_D0_C0_Visible));
            RaisePropertyChanged(nameof(IsLayout_D0_C1_Visible));
            RaisePropertyChanged(nameof(IsLayout_D1_C0_Visible));
            RaisePropertyChanged(nameof(IsLayout_D1_C1_Visible));
            RaisePropertyChanged(nameof(CurrentLayoutName));
            RaisePropertyChanged(nameof(LayoutAccentColor));
            RaisePropertyChanged(nameof(LayoutBackgroundColor));
        }

        // -------- Panel Visibility 프로퍼티 -------
        public bool IsPropertyVisible => true;

        private bool _isVelocityProfileVisible = true;
        public bool IsVelocityProfileVisible
        {
            get => _isVelocityProfileVisible;
            set
            {
                if (_isVelocityProfileVisible != value)
                {
                    _isVelocityProfileVisible = value;
                    RaisePropertyChanged(nameof(IsVelocityProfileVisible));
                }
            }
        }

        private bool _isGridVisible = true;
        public bool IsGridVisible
        {
            get => _isGridVisible;
            set
            {
                if (_isGridVisible != value)
                {
                    _isGridVisible = value;
                    RaisePropertyChanged(nameof(IsGridVisible));
                }
            }
        }

        private bool _isTimeChartVisible = true;
        public bool IsTimeChartVisible
        {
            get => _isTimeChartVisible;
            set
            {
                if (_isTimeChartVisible != value)
                {
                    _isTimeChartVisible = value;
                    RaisePropertyChanged(nameof(IsTimeChartVisible));
                }
            }
        }

        private bool _isXYChartVisible = true;
        public bool IsXYChartVisible
        {
            get => _isXYChartVisible;
            set
            {
                if (_isXYChartVisible != value)
                {
                    _isXYChartVisible = value;
                    RaisePropertyChanged(nameof(IsXYChartVisible));
                }
            }
        }

        // ===== 입력 / 그래프 모드 segmented 토글 =====
        private bool _isInputMode = true;
        public bool IsInputMode
        {
            get => _isInputMode;
            set
            {
                if (_isInputMode != value)
                {
                    _isInputMode = value;
                    RaisePropertyChanged(nameof(IsInputMode));
                    if (value && IsGraphMode) IsGraphMode = false;
                }
            }
        }

        private bool _isGraphMode = false;
        public bool IsGraphMode
        {
            get => _isGraphMode;
            set
            {
                if (_isGraphMode != value)
                {
                    _isGraphMode = value;
                    RaisePropertyChanged(nameof(IsGraphMode));
                    if (value && IsInputMode) IsInputMode = false;
                }
            }
        }

        // 그래프 내부 y-t / x-y 토글
        private bool _isYTChartActive = true;
        public bool IsYTChartActive
        {
            get => _isYTChartActive;
            set
            {
                if (_isYTChartActive != value)
                {
                    _isYTChartActive = value;
                    RaisePropertyChanged(nameof(IsYTChartActive));
                    if (value) { IsXYChartActive = false; IsYXChartActive = false; }
                }
            }
        }

        private bool _isXYChartActive = false;
        public bool IsXYChartActive
        {
            get => _isXYChartActive;
            set
            {
                if (_isXYChartActive != value)
                {
                    _isXYChartActive = value;
                    RaisePropertyChanged(nameof(IsXYChartActive));
                    if (value) { IsYTChartActive = false; IsYXChartActive = false; }
                }
            }
        }

        private bool _isYXChartActive = false;
        public bool IsYXChartActive
        {
            get => _isYXChartActive;
            set
            {
                if (_isYXChartActive != value)
                {
                    _isYXChartActive = value;
                    RaisePropertyChanged(nameof(IsYXChartActive));
                    if (value) { IsYTChartActive = false; IsXYChartActive = false; }
                }
            }
        }

        // -------- Chart ViewModels -------
        public PostGridViewModel GridViewModel { get; private set; }
        public PostTimeChartViewModel ChartViewModel { get; private set; }
        public PostChartViewModel XYChartViewModel { get; private set; }
        public PostChartViewModel YXChartViewModel { get; private set; }

        // SciChart에서 사용할 데이터 시리즈
        private XyDataSeries<double, double> _velocityLineDataSeries;
        public XyDataSeries<double, double> VelocityLineDataSeries
        {
            get => _velocityLineDataSeries;
            set
            {
                if (_velocityLineDataSeries != value)
                {
                    _velocityLineDataSeries = value;
                    RaisePropertyChanged(nameof(VelocityLineDataSeries));
                }
            }
        }
        public Action ChartRefreshRequested { get; set; }

        private void UpdateVelocityLineDataSeries()
        {

            if (_uploadedVelocityLines == null || _uploadedVelocityLines.Length == 0 || (_lastDriveModePath == null && _uploadedVelocityLines.All(value => value == 0)))   // 고른 파일은 전부 0 이어도 그대로(정차 · 지상 대기, 12/21 공주대 의견서)
            {
                SetDefaultVelocity();   // 이전에는 여기서 차트를 다시 그리지 않아 화면과 실제 프로파일이 달랐다
            }
            {
                // 데이터 시리즈 초기화
                if (VelocityLineDataSeries == null)
                {
                    VelocityLineDataSeries = new XyDataSeries<double, double> { SeriesName = "Speed Profile" };
                }
                else
                {
                    VelocityLineDataSeries.Clear();
                }

                // 시간 축 생성 (예: 인덱스를 시간으로 사용)
                for (int i = 0; i < _uploadedVelocityLines.Length; i++)
                {
                    double time = i * 0.001; // 1 step = 0.001 sec // 필요에 따라 시간 값을 조정하세요.
                    double velocity = _uploadedVelocityLines[i];
                    VelocityLineDataSeries.Append(time, velocity);
                }

                ChartRefreshRequested?.Invoke();
                UpdateProfileCaption();


            }
        }

        public void SetDefaultVelocity()
        {
            // 합리적인 기본 프로파일(DefaultProfiles\{DefaultProfileFile}). 파일이 없을 때만 아래 예비 사다리꼴
            var def = ProfileFile.ReadDefault(DefaultProfileFile);
            if (def != null) { _uploadedVelocityLines = def; return; }

            _uploadedVelocityLines = new double[LinesLength];

            int firstQuater = (int)Math.Floor(LinesLength / 4.0);
            int thirdQuater = (int)Math.Floor(LinesLength * 3.0 / 4.0);
            for (int i = 0; i < LinesLength; i++)
            {
                if (i < firstQuater)
                {
                    _uploadedVelocityLines[i] = maxVelocity * i / firstQuater;
                }
                else if (i < thirdQuater)
                {
                    _uploadedVelocityLines[i] = maxVelocity;
                }
                else
                {
                    _uploadedVelocityLines[i] = maxVelocity * (LinesLength - i) / (LinesLength - thirdQuater);
                }
            }
        }

        public void UploadVelocityFile()
        {
            if (BlockWhileRunning("loading a profile")) return;
            OpenFileDialog openFileDialog = new OpenFileDialog
            {
                Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
                Title = "Select Speed Profile (ratio 0 to 1; one value per line at 0.001 s, or two columns: time s, value)",
                InitialDirectory = HoRang2Sea.Services.ProfileFile.BrowseFolder
            };
            if (openFileDialog.ShowDialog() != true) return;   // 고르지 않으면 지금 프로파일 그대로
            if (!ProfileFile.ConfirmForModel(openFileDialog.FileName, "FishingBoat")) return;   // 다른 모델의 프로파일이면 묻는다(12/21 공주대 의견서)

            // 검사 · 보간 · 범위 안내(RunSupport.ProfileFile). 못 읽으면 지금 프로파일을 그대로 둔다
            // (2026-10-05 — 이전에는 못 읽은 줄을 0으로 넣고, 시간 열이 있어도 한 줄 = 1 ms 로 읽었다)
            var values = ProfileFile.ReadForUi(openFileDialog.FileName, ProfileKind.SpeedRatio);
            if (values == null) return;
            _lastDriveModePath = openFileDialog.FileName;
            MarkResultsChanged();
            _uploadedVelocityLines = values;
            UpdateVelocityLineDataSeries();
        }
        public double[] GetUploadedVelocityLines()
        {
            return _uploadedVelocityLines; // 배열 반환
        }
        public void RemoveText()
        {
            if (BlockWhileRunning("removing the profile")) return;
            MarkResultsChanged();
            _uploadedVelocityLines = null;
            _lastDriveModePath = null;   // 설정 저장 시 지운 파일 경로가 남지 않게
            SetDefaultVelocity();
            UpdateVelocityLineDataSeries();
        }

        public List<FishingBoatMWDataModel> FishingBoatMWInputs = new()
        {
			//Slip  ( 개수 : 1 )
			new("Propeller_pitch"),
			new("Speed_profile"),
			new("Ambient temperature"),
			new("Stack channel length"),
			new("Stack initial temperature"),
			new("Length of cell"),
			new("Width of cell"),
			new("Membrane thickness of cell"),
			new("Catalyst thickness of cell"),
			new("GDL thickness of cell"),
			new("Bipolar plates thickness of cell"),
			new("Gas channel depth of cell"),
			new("Gas channel width of cell"),
			new("Channel pitch of cell"),
			new("Channel thickness of cell"),
			new("Channel number of cell"),
			new("Active area of cell"),
			new("Number of cell"),
			new("Anode stoichiometry"),
			new("Cathode stoichiometry"),
			new("Inducer tip inlet diameter"),
			new("Hub inlet diameter"),
			new("Impeller inlet width"),
			new("Impeller inlet tip diameter"),
			new("Roughness"),
			new("Blade inlet angle"),
			new("Blade exit angle"),
			new("Inlet stagnation sonic velocity"),
			new("Inlet pressure"),
			new("Inlet temperature"),
			new("Inlet relative humidity"),
			new("Alpha2b"),
			new("Length of compressor"),
			new("Plenum volume"),
			new("Diffuser inlet diameter"),
			new("Impeller outlet tip diameter"),
			new("Impeller outlet width"),
			new("Number of impeller blades"),
			new("Impeller inlet length"),
			new("Valve opening coefficient"),
			new("Air humidifier manifold inlet diameter"),
			new("Air humidifier shell diameter"),
			new("Air humidifier wall thickness"),
			new("Air humidifier manifold length"),
			new("Air humidifier membrane inner diameter"),
			new("Air humidifier membrane thickness"),
			new("Number of humidifier membrane in cathode"),
			new("Air humidifier membrane length"),
			new("Fresh water pump efficiency"),
			new("Fresh water pump inlet pressure"),
			new("Fresh water pump outlet pressure"),
			new("Fresh water pump maximum flow rate"),
			new("Sea water pump efficiency"),
			new("Sea water pump inlet pressure"),
			new("Sea water pump outlet pressure"),
			new("Sea water pump maximum flow rate"),
			new("Sea water temperature"),
			new("Heat exchanger active area"),
			new("Heat exchanger overall heat transfer coefficient"),
			new("Heat exchanger temperature setting"),
			new("Intercooler inlet coolant mass flow rate"),
			new("Intercooler inlet relative humidity"),
			new("Intercooler inlet coolant temperature"),
			new("Intercooler area")
        };

        public void ResetInputs()
        {
            FishingBoatMWInputs.Clear();
            FishingBoatMWInputs = new List<FishingBoatMWDataModel>
            {
			//Slip  ( 개수 : 1 )
			new("Propeller_pitch"),
			new("Speed_profile"),
			new("Ambient temperature"),
			new("Stack channel length"),
			new("Stack initial temperature"),
			new("Length of cell"),
			new("Width of cell"),
			new("Membrane thickness of cell"),
			new("Catalyst thickness of cell"),
			new("GDL thickness of cell"),
			new("Bipolar plates thickness of cell"),
			new("Gas channel depth of cell"),
			new("Gas channel width of cell"),
			new("Channel pitch of cell"),
			new("Channel thickness of cell"),
			new("Channel number of cell"),
			new("Active area of cell"),
			new("Number of cell"),
			new("Anode stoichiometry"),
			new("Cathode stoichiometry"),
			new("Inducer tip inlet diameter"),
			new("Hub inlet diameter"),
			new("Impeller inlet width"),
			new("Impeller inlet tip diameter"),
			new("Roughness"),
			new("Blade inlet angle"),
			new("Blade exit angle"),
			new("Inlet stagnation sonic velocity"),
			new("Inlet pressure"),
			new("Inlet temperature"),
			new("Inlet relative humidity"),
			new("Alpha2b"),
			new("Length of compressor"),
			new("Plenum volume"),
			new("Diffuser inlet diameter"),
			new("Impeller outlet tip diameter"),
			new("Impeller outlet width"),
			new("Number of impeller blades"),
			new("Impeller inlet length"),
			new("Valve opening coefficient"),
			new("Air humidifier manifold inlet diameter"),
			new("Air humidifier shell diameter"),
			new("Air humidifier wall thickness"),
			new("Air humidifier manifold length"),
			new("Air humidifier membrane inner diameter"),
			new("Air humidifier membrane thickness"),
			new("Number of humidifier membrane in cathode"),
			new("Air humidifier membrane length"),
			new("Fresh water pump efficiency"),
			new("Fresh water pump inlet pressure"),
			new("Fresh water pump outlet pressure"),
			new("Fresh water pump maximum flow rate"),
			new("Sea water pump efficiency"),
			new("Sea water pump inlet pressure"),
			new("Sea water pump outlet pressure"),
			new("Sea water pump maximum flow rate"),
			new("Sea water temperature"),
			new("Heat exchanger active area"),
			new("Heat exchanger overall heat transfer coefficient"),
			new("Heat exchanger temperature setting"),
			new("Intercooler inlet coolant mass flow rate"),
			new("Intercooler inlet relative humidity"),
			new("Intercooler inlet coolant temperature"),
			new("Intercooler area")
            };
        }

        public FishingBoatModuleViewModel()
        {
            Database = GetDatabaseDefinition();

            //DeleteInVisibleData();
            MainViewModel = App.Container.GetInstance<MainViewModel>();
            Data = new ObservableCollection<ColumnDefinition>();
            OutputData = new ObservableCollection<OutputDefinition>();

            //upload 속도 프로파일
            UploadVelocityCommand = new DelegateCommand(UploadVelocityFile);

            //upload 된 프로파일 삭제
            RemoveTextCommand = new DelegateCommand(RemoveText);

            // 레이아웃 선택
            SelectLayoutCommand = new DelegateCommand(ShowLayoutSelectionDialog);

            // 데이터 시리즈 초기화
            VelocityLineDataSeries = new XyDataSeries<double, double> { SeriesName = "Speed Profile" };

            // 데이터 시리즈 적용
            SetDefaultVelocity();
            UpdateVelocityLineDataSeries();

            // Chart ViewModels 초기화
            GridViewModel = new PostGridViewModel("Grid Properties", this);
            ChartViewModel = new PostTimeChartViewModel("Time Chart", this);
            XYChartViewModel = new PostChartViewModel("XY Chart", this);
            YXChartViewModel = new PostChartViewModel("YX Chart", this) { UseXAxisVariable = true };
            // 그래프 첫 화면 기본 변수(2026-10-06 — 이전에는 비어 있었다). Import Data 에서 바꿀 수 있다.
            foreach (var __n in new[] { "System speed profile", "Stack net power", "Battery SOC(State Of Charge)" })
                if (!ChartViewModel.ChartYItems.Contains(__n)) ChartViewModel.ChartYItems.Add(__n);
        }


        public FishingBoatModuleViewModel(string displayName)
        {
            DisplayName = displayName;
            IsClosed = false;
            IsActive = true;
        }

        public void DeleteInVisibleData()
        {

            // Input Data Visible 
            //초기값 설정
            foreach (var Tables in Database.Tables)
            {
                foreach (var Columns in Tables.Columns)
                {
                    Tables.Columns_Visible.Add(Columns);
                }
            }

            ObservableCollection<ColumnDefinition> removeData = new ObservableCollection<ColumnDefinition>();
            foreach (var Tables in Database.Tables)
            {
                foreach (var Columns in Tables.Columns)
                {
                    if (Columns.IsVisible == false)
                    {
                        removeData.Add(Columns);
                    }
                }

                for (int i = 0; i < removeData.Count; i++)
                {
                    Tables.Columns_Visible.Remove(removeData);
                }
                removeData.Clear();
            }

            foreach (var Tables in Database.Tables)
            {
                Tables.VisibleData.Add(Tables.ImageDefinition);
                foreach (var Columns in Tables.Columns_Visible)
                {
                    Tables.VisibleData.Add(Columns);
                }
            }


            //OutputData Visible 

            if (BaseMWModel is FishingBoatMW FishingBoatMW)
            {
                foreach (var Tables in Database.Tables)
                {
                    foreach (var outdata in FishingBoatMW.FishingBoatMWOuts)
                    {
                        if (Tables.Name.Equals(outdata.Parent))
                        {
                            var OutputDefinition = new OutputDefinition
                            {
                                Name = outdata.Name,
                                IsVisible = false,
                                TableName = Tables.Name,
                                Unit = outdata.Unit,
                            };
                            OutputDefinition.Ob = outdata.SubjectValue.Sample(TimeSpan.FromSeconds(0.2)).Subscribe(x => Application.Current.Dispatcher.BeginInvoke(new Action(delegate { OutputDefinition.Value = x.ToString(); }))); ;
                            Tables.OutputColumns.Add(OutputDefinition);

                        }
                    }
                }
            }
        }

        public void InputShowHideRefresh(ColumnDefinition selData)
        {
            if (selData.IsVisible == true)
            {
                ColumnDefinition RemoveData = new ColumnDefinition();
                foreach (var Tables in Database.Tables)
                {
                    if (Tables.Name.Equals(selData.TableName))
                    {
                        foreach (var Columns in Tables.Columns_Visible)
                        {
                            if (Columns == selData)
                            {
                                RemoveData = Columns;
                            }
                        }
                        if (RemoveData == selData)
                        {
                            Tables.Columns_Visible.Remove(RemoveData);
                            Tables.VisibleData.Remove(RemoveData);
                        }
                    }
                }
            }

            else if (selData.IsVisible == false)
            {
                foreach (var Tables in Database.Tables)
                {
                    if (Tables.Name.Equals(selData.TableName))
                    {
                        Tables.Columns_Visible.Add(selData);
                        Tables.VisibleData.Add(selData);
                    }
                }
            }
            //selData.Init = "Test";
            selData.IsVisible = !selData.IsVisible;
        }


        public void OutputShowHideRefresh(OutputDefinition selData)
        {
            if (selData.IsVisible == true)
            {
                OutputDefinition RemoveData = new OutputDefinition();
                foreach (var Tables in Database.Tables)
                {
                    if (Tables.Name.Equals(selData.TableName))
                    {
                        Tables.VisibleData.Remove(selData);
                    }
                }
            }

            else if (selData.IsVisible == false)
            {
                foreach (var Tables in Database.Tables)
                {
                    if (Tables.Name.Equals(selData.TableName))
                    {
                        Tables.VisibleData.Add(selData);
                    }
                }
            }

            selData.IsVisible = !selData.IsVisible;
        }


        public DatabaseDefinition GetDatabaseDefinition()
        {
            using (var stream = GetDataStream(@"FishingBoatModel.xml"))
            {
                var serializer = new XmlSerializer(typeof(DatabaseDefinition));
                var database = (DatabaseDefinition)serializer.Deserialize(stream);

                if (database != null && database.Tables != null)
                {
                    var layoutTable = database.Tables.FirstOrDefault(t => t.Name == "Layout");
                    if (layoutTable != null && layoutTable.Columns != null)
                    {
                        foreach (var column in layoutTable.Columns)
                        {
                            if (column.Name == "Mode" || column.Name == "Design_Layout" || column.Name == "Control_Layout")
                            {
                                column.IsVisible = false;
                            }
                        }
                    }
                }

                return database;
            }
        }

        public Stream GetDataStream(string fileName)
        {
            //string projectpath = System.IO.Directory.GetParent(System.Environment.CurrentDirectory).Parent.FullName;
            //string path = projectpath + @"\Models\" + fileName;
            string path = AppDomain.CurrentDomain.BaseDirectory + @"Models\" + fileName;
            return File.OpenRead(path);
        }

        public void DiagramDoubleClicked(object args)
        {
            //MessageBox.Show(args.GetType().ToString());
            if (args is ReadOnlyCollection<DiagramItem>)
            {
                var selDatas = args as ReadOnlyCollection<DiagramItem>;
                if (selDatas.Count > 0)
                {
                    var seldata = selDatas[0];
                    DiagramItem Items;

                    var styleId = seldata.CustomStyleId?.ToString();
                    if (styleId == "columnStyle" || styleId == "ImageStyle")
                    {
                        Items = seldata.ParentItem;
                    }
                    else
                    {
                        Items = seldata;
                    }

                    // 단일 클릭(SelectionChanged)에서도 호출되므로, 부품(테이블)이 아닌 항목(커넥터/출력 등) 선택 시 안전하게 무시
                    if (!(Items?.DataContext is TableDefinition ItemsData)) return;
                    string selTableName = ItemsData.Name;
                    foreach (var Tables in Database.Tables)
                    {
                        if (Tables.Name.Equals(selTableName))
                        {
                            Data.Clear();
                            OutputData.Clear();
                            Data.Add(Tables.Columns);
                            OutputData.Add(Tables.OutputColumns);

                        }
                    }

                    PropertyImagePath = @"/Resource/Detail/" + selTableName + @"Detail.svg";
                    //Data = new DictionaryWrapper<object>(dict);
                }

            }
        }

        // ===== 시뮬 진행 표시 (충남대 #5: 그래프 안 열어도 작동/진행 확인) =====
        private System.Windows.Threading.DispatcherTimer _simTimer;
        private int _simTotalSteps = 0;
        private DateTime _simStart;
        private const double SimBarWidth = 78.0;

        private string _simStateText = "Idle";
        public string SimStateText { get => _simStateText; set { if (_simStateText != value) { _simStateText = value; RaisePropertyChanged(nameof(SimStateText)); } } }
        private string _simPercentText = "";
        public string SimPercentText { get => _simPercentText; set { if (_simPercentText != value) { _simPercentText = value; RaisePropertyChanged(nameof(SimPercentText)); } } }
        private string _simTimeText = "";
        public string SimTimeText { get => _simTimeText; set { if (_simTimeText != value) { _simTimeText = value; RaisePropertyChanged(nameof(SimTimeText)); } } }
        private double _simProgressWidth = 0;
        public double SimProgressWidth { get => _simProgressWidth; set { if (_simProgressWidth != value) { _simProgressWidth = value; RaisePropertyChanged(nameof(SimProgressWidth)); } } }
        private System.Windows.Media.Brush _simStatusBrush = System.Windows.Media.Brushes.Gray;
        public System.Windows.Media.Brush SimStatusBrush { get => _simStatusBrush; set { _simStatusBrush = value; RaisePropertyChanged(nameof(SimStatusBrush)); } }
        // 실행 뒤에 입력 · 레이아웃 · 프로파일을 바꾸면 지난 결과가 지금 입력과 다르다고 표시한다(12/21 공주대 의견서 —
        // 이전에는 바꾼 뒤에도 'Done 100%' 와 지난 그래프가 그대로 남아 새 조건의 결과처럼 보였다)
        private void MarkResultsChanged()
        {
            if (BaseMWModel is GenericPortDllModel __a && __a.IsSimulationActive) { _changedDuringRun = true; return; }   // 실행 중에 고치면 끝난 뒤 표시
            if (!(BaseMWModel is GenericPortDllModel __m) || !__m.HasRecordedData) return;
            if (_simTimer != null && _simTimer.IsEnabled) UpdateSimStatus();   // 막 끝난 실행의 상태 · History 결과를 먼저 적는다
            __m.ResultsOutdated = true;
            _simTimer?.Stop();
            SimStateText = "Inputs changed: run again";
            SimPercentText = "";
            SimStatusBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC7, 0x7B, 0x30));
        }
        public override void OnInputEdited() => MarkResultsChanged();
        private bool _changedDuringRun;   // 실행 · 일시정지 중에 입력을 고쳤는지(이번 실행에는 들어가지 않는다)
        private string _historyFile;   // 이번 실행의 History 파일. 끝나면 결과(Done · Stopped · NaN)를 적는다(12/21 공주대 의견서)

        // 입력 화면 프로파일 창 제목 = 프로파일 이름 · 길이 · 값 범위(12/21 공주대 · 홍익대 의견서 — 어떤 프로파일이 들어가 있는지 보이게)
        private string _profileCaption = "Speed Profile";
        public string ProfileCaption { get => _profileCaption; private set { if (_profileCaption != value) { _profileCaption = value; RaisePropertyChanged(nameof(ProfileCaption)); } } }
        private void UpdateProfileCaption()
        {
            try { ProfileCaption = ProfileFile.Describe("Speed Profile", ProfileSourceLabel, _uploadedVelocityLines, "(speed ratio)", false); } catch { }
        }
        private void StartSimMonitor()
        {
            _changedDuringRun = false;
            _simStart = DateTime.Now;
            _simTotalSteps = (_uploadedVelocityLines != null && _uploadedVelocityLines.Length > 0) ? _uploadedVelocityLines.Length : LinesLength;
            if (_simTimer == null)
            {
                _simTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                _simTimer.Tick += (s, e) => UpdateSimStatus();
            }
            _simTimer.Start();
            UpdateSimStatus();
        }
        private void UpdateSimStatus()
        {
            if (!(BaseMWModel is FishingBoatMW mw)) return;
            int step = mw.Step;
            double prog = _simTotalSteps > 0 ? Math.Min(1.0, (double)step / _simTotalSteps) : 0;
            bool alive = mw.CalculateThread != null && mw.CalculateThread.IsAlive;
            bool started = (DateTime.Now - _simStart).TotalMilliseconds > 800;
            SimProgressWidth = prog * SimBarWidth;
            SimPercentText = prog.ToString("P0");
            SimTimeText = $"{step * 0.001:F0} / {_simTotalSteps * 0.001:F0} s   (recorded every {mw.RunRecordInterval * 0.001:0.###} s)";   // 12/21 공주대 의견서

            if (mw.IsPause)
            {
                SimStateText = "Paused";
                SimStatusBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC7, 0x7B, 0x30));
            }
            else if (!alive && started)
            {
                if (prog >= 0.98)
                {
                    SimStateText = "Done"; SimProgressWidth = SimBarWidth; SimPercentText = "100%";
                    if (_historyFile != null) { var __hf = _historyFile; _historyFile = null; string __r = $"Done, {_simTotalSteps * 0.001:F0} s"; System.Threading.Tasks.Task.Run(() => VehicleSaveData.WriteRunResult(__hf, __r)); }   // History 에 결과(12/21)
                    SimStatusBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2E, 0x6D, 0xB4));
                }
                else
                {
                    SimStateText = mw.NaNDetected ? "Stopped (NaN)" : "Stopped";
                    if (_historyFile != null) { var __hf = _historyFile; _historyFile = null; string __r = mw.NaNDetected ? $"Stopped: NaN at {mw.NaNStep * 0.001:F1} s" : $"Stopped at {step * 0.001:F0} s"; System.Threading.Tasks.Task.Run(() => VehicleSaveData.WriteRunResult(__hf, __r)); }
                    SimStatusBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x78, 0x90, 0x9C));
                }
                _simTimer?.Stop();
                if (_changedDuringRun) { _changedDuringRun = false; MarkResultsChanged(); }   // 실행 중에 고친 입력은 이번 결과에 없다(12/21)
            }
            else
            {
                SimStateText = "Running";
                SimStatusBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2E, 0x8B, 0x57));
            }
        }

        public void OnClickCalculateButton()
        {
            if (BaseMWModel is FishingBoatMW FishingBoatMW)
            {
                // 일시정지 상태였으면 재개만 하고 리턴
                if (FishingBoatMW.IsPause == true)
                {
                    Debug.WriteLine("FishingBoat: 일시정지 상태 -> 재개");

                    // 그래프 재개
                    try
                    {
                        if (ChartViewModel != null)
                        {
                            ChartViewModel.ResetPauseState();
                            Debug.WriteLine("FishingBoat: TimeChart 재개");
                        }

                        if (XYChartViewModel != null)
                        {
                            XYChartViewModel.ResetPauseState(); YXChartViewModel?.ResetPauseState();
                            Debug.WriteLine("FishingBoat: XYChart 재개");
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"FishingBoat: 그래프 재개 실패: {ex.Message}");
                    }

                    FishingBoatMW.manualEvent.Set();
                    FishingBoatMW.IsPause = false;
                    IsGraphMode = true;   // 재개할 때도 그래프 화면으로
                    MainViewModel.Status = "Calculation Resumed";
                    return;
                }

                // 이미 실행 중이면 아무것도 하지 않음
                if (FishingBoatMW.CalculateThread != null && FishingBoatMW.CalculateThread.IsAlive)
                {
                    Debug.WriteLine("FishingBoat: 이미 계산 실행 중");
                    IsGraphMode = true;   // 계산이 도는 중에 Run 을 다시 눌러도 그래프 화면으로
                    MainViewModel.Status = "Calculation already running";
                    return;
                }

                // 표의 Min ~ Max 를 벗어난 입력이나 개수 칸의 소수가 있으면 묻는다(12/21 공주대 의견서)
                if (!GridInput.ConfirmRanges(Database)) return;

                // 새로운 계산 시작
                Debug.WriteLine("FishingBoat: 새로운 계산 시작");

                // 이전 상태 정리 (CityBus와 동일한 조건)
                if (FishingBoatMW.IsinitValue == true || (FishingBoatMW.CalculateThread != null && FishingBoatMW.CalculateThread.IsAlive))
                {
                    Debug.WriteLine("FishingBoat: 이전 상태 정리 - StopCalculation() 호출");
                    FishingBoatMW.StopCalculation();
                }

                // 그래프 완전 초기화
                try
                {
                    if (ChartViewModel != null)
                    {
                        ChartViewModel.ClearChart();
                        Debug.WriteLine("FishingBoat: TimeChart 초기화 완료");
                    }

                    if (XYChartViewModel != null)
                    {
                        XYChartViewModel.ClearChart(); YXChartViewModel?.ClearChart();
                        Debug.WriteLine("FishingBoat: XYChart 초기화 완료");
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"FishingBoat: 그래프 초기화 실패: {ex.Message}");
                }

                if (_uploadedVelocityLines == null || (_lastDriveModePath == null && _uploadedVelocityLines.All(value => value == 0)))   // 고른 파일은 전부 0 이어도 그대로(정차 · 지상 대기, 12/21 공주대 의견서)
                {
                    SetDefaultVelocity();
                }
                FishingBoatMW.SetDriveModes(_uploadedVelocityLines);

                Debug.WriteLine($"FishingBoat input list length : {FishingBoatMWInputs.Count}");
                // Index-based value mapping (skip profile items, stop at MWInputs.Count) — Ground 패턴으로 통일
                var badCells = new List<string>();   // 숫자가 아닌 칸(그대로 돌리면 뒤 입력이 한 포트씩 밀린다)
                int i = 0;
                bool inputsFull = false;
                foreach (var Table in Database.Tables)
                {
                    if (inputsFull) break;
                    foreach (var Column in Table.Columns)
                    {
                        string colName = Column.Name?.ToLower() ?? "";
                        if (colName.Contains("working_rpm") || colName.Contains("working_torque") || colName.Contains("torque_profile") || colName.Contains("rpm_profile"))
                            continue;

                        if (i >= FishingBoatMWInputs.Count) { inputsFull = true; break; }

                        double result = 0;
                        if (!GridInput.TryParse(Column.Init, out result))
                        {
                            badCells.Add($"{Table.Name} / {Column.Name}: '{Column.Init}'");
                            continue;
                        }

                        double adjustedValue = result;   // 레이아웃과 상관없이 그리드 값 그대로 DLL 에(2026-10-05 — 이전에는 Design · Control 에서 일부 칸을 25% 옮겼다)

                        FishingBoatMWInputs[i].Value = adjustedValue;
                        Debug.WriteLine($"[{i}] XML '{Column.Name}' -> Input '{FishingBoatMWInputs[i].Name}' = {adjustedValue}");
                        i++;
                    }
                }
                Debug.WriteLine($"FishingBoat input list length : {FishingBoatMWInputs.Count}, mapped: {i}");
                if (badCells.Count > 0) { GridInput.ShowInvalid(badCells); return; }
                FishingBoatMW.FishingBoatMWInputs = FishingBoatMWInputs;

                // ViewModel의 레이아웃 설정을 Model로 전달 (그래프 패턴 변경용)
                FishingBoatMW.DesignLayout = DesignLayout;
                FishingBoatMW.ControlLayout = ControlLayout;
                Debug.WriteLine($"FishingBoat: Layout 설정 - Design={DesignLayout}, Control={ControlLayout}");

                FishingBoatMW.ProfileSource = ProfileSourceLabel;
                FishingBoatMW.ProfileSourcePath = _lastDriveModePath;   // HR2Tester 가 같은 파일을 다시 읽는다(2026-10-06)
                try   // 차트 제목 = 레이아웃 · 프로파일, 값 그리드 Min · Max 는 실행마다 새로 센다(2026-10-06)
                {
                    var __g = BaseMWModel as GenericPortDllModel;
                    string __src = __g?.ProfileSource ?? "";
                    if (__src.StartsWith("(work mode") && __g.ExtraProfileSources.Count > 0) __src = "Work · " + string.Join(" / ", __g.ExtraProfileSources.Values);
                    string __title = CurrentLayoutName + (__src.Length > 0 ? " · " + __src : "");
                    if (__g != null) __g.RunTitle = __title;   // CSV 옆 _info.txt 에 적는다(12/21)
                    if (ChartViewModel != null) ChartViewModel.ChartTitleText = __title;
                    if (XYChartViewModel != null) XYChartViewModel.ChartTitleText = __title;
                    if (YXChartViewModel != null) YXChartViewModel.ChartTitleText = __title;
                    GridViewModel?.ResetStats();
                }
                catch { }
                SaveConfigToHistory();   // 실제로 실행을 시작할 때만 History 에 남긴다(직전과 같으면 건너뜀)
                IsGraphMode = true;   // Run 할 때마다 그래프 화면으로(입력 칸 오류로 멈출 때는 입력 화면에 남음)
                FishingBoatMW.Calculate();
                StartSimMonitor();
            }
        }

        public void OnClickPauseButton()
        {
            if (BaseMWModel is FishingBoatMW FishingBoatMW)
            {
                if (FishingBoatMW.CalculateThread != null && FishingBoatMW.CalculateThread.IsAlive)
                {
                    FishingBoatMW.manualEvent.Reset();
                    FishingBoatMW.IsPause = true;
                    MainViewModel.Status = "Calculation Paused";

                    // 그래프 일시정지
                    try
                    {
                        Debug.WriteLine("FishingBoat: 그래프 일시정지");

                        if (ChartViewModel != null)
                        {
                            ChartViewModel.PauseChart();
                            Debug.WriteLine("FishingBoat: TimeChart 일시정지");
                        }

                        if (XYChartViewModel != null)
                        {
                            XYChartViewModel.PauseChart(); YXChartViewModel?.PauseChart();
                            Debug.WriteLine("FishingBoat: XYChart 일시정지");
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"FishingBoat: 그래프 일시정지 실패: {ex.Message}");
                    }
                }
            }
        }
        public void OnClickStopButton()
        {
            if (BaseMWModel is FishingBoatMW FishingBoatMW)
            {
                if (FishingBoatMW.CalculateThread != null && FishingBoatMW.CalculateThread.IsAlive)
                {
                    // 계산만 멈춘다. 그래프 · 멈춘 위치 · 출력값은 다음 Run 까지 남긴다(이전에는 Stop 이 모두 지웠다, 2026-10-05)
                    FishingBoatMW.StopCalculation(keepResults: true);
                    MainViewModel.Status = "Calculation Stopped";
                }
                else
                {
                    MainViewModel.Status = "No active calculation to stop.";
                }
            }
        }


        public void OnClickNextStepButton()
        {
            //값 입력이 되어있는 상태인지, 아닌지 구분 ( bool) 
            //입력되어있으면 그냥 step 호출, 현재 step 변수를 i가 아닌 전역변수로 설정 
            //안되어 있으면 초기화 후 step 호출 

            if (BaseMWModel is FishingBoatMW FishingBoatMW)
            {
                if (FishingBoatMW.IsPause == true) // 일시정지 상태일 경우에만 실행
                {
                    if (FishingBoatMW.CalculateThread != null && FishingBoatMW.CalculateThread.IsAlive)
                    {
                        FishingBoatMW.OneStep();

                    }

                }
            }

        }

        public void OnClickSaveButton()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Vehicle Config (*.hr2v)|*.hr2v|All files (*.*)|*.*",
                DefaultExt = ".hr2v",
                FileName = "FishingBoat_Config",
                InitialDirectory = VehicleSaveData.GetDefaultDir("FishingBoat")
            };
            if (dialog.ShowDialog() == true)
            {
                try
                {
                    var saveData = BuildSaveData();
                    saveData.Save(dialog.FileName);
                    VehicleSaveData.RememberDir("FishingBoat", dialog.FileName);
                    System.Windows.MessageBox.Show("Save complete", "Save", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show($"Save failed: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
        }

        // 현재 입력 상태로 저장 데이터 구성 (수동 Save / History 공용).
        private VehicleSaveData BuildSaveData()
        {
            return new VehicleSaveData
            {
                VehicleType = "FishingBoat",
                DesignLayout = DesignLayout,
                ControlLayout = ControlLayout,
                DriveModePath = _lastDriveModePath,
                DatabaseXml = VehicleSaveData.SerializeDatabase(Database)
            };
        }

        // Run 시 현재 입력 스냅샷을 History에 자동 저장(직전과 동일하면 skip, 최근 20개 유지).
        /// <summary>리본 Reset Inputs: 바꿀 수 있는 입력을 이 모델의 기본값으로(레이아웃과 불러온 프로파일은 그대로). 실행 중이면 막고, 바꿀 것을 보여 주고 묻는다(12/21 공주대 의견서).</summary>
        public void OnClickResetInputsButton()
        {
            if (BlockWhileRunning("resetting the inputs")) return;
            var __def = GetDatabaseDefinition();
            var (__n, __list) = VehicleSaveData.DiffInputs(Database, __def);
            if (__n == 0)
            {
                System.Windows.MessageBox.Show(System.Windows.Application.Current?.MainWindow, "All inputs already have the default values of this model.", "Reset Inputs",
                                               System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }
            var __lines = (__list ?? "").Split('\n');
            string __shown = string.Join("\n", __lines.Take(12)) + (__lines.Length > 12 ? "\n…" : "");
            if (System.Windows.MessageBox.Show(System.Windows.Application.Current?.MainWindow,
                    $"Set {__n} input{(__n == 1 ? "" : "s")} back to the default values of this model?\n\n{__shown}\n\nThe layout and the loaded profile stay as they are.",
                    "Reset Inputs", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question, System.Windows.MessageBoxResult.No) != System.Windows.MessageBoxResult.Yes) return;
            VehicleSaveData.RestoreDefaults(Database, __def);
            MarkResultsChanged();
        }

        public override void SaveConfigToHistory()
        {
            try { var __d = BuildSaveData(); var (__n, __chg) = VehicleSaveData.DiffInputs(Database, GetDatabaseDefinition()); if (BaseMWModel is HoRang2Sea.Models.GenericPortDllModel __gm) { __gm.RunChangedCount = __n; __gm.RunChangedInputs = __chg; } __d.ChangedInputs = __chg; __d.Summary = ChartViewModel?.ChartTitleText + (__n > 0 ? $"  ·  {__n} input{(__n == 1 ? "" : "s")} changed" : ""); _historyFile = __d.SaveToHistory("FishingBoat"); } catch { }   // 바꾼 입력 수 · 목록(12/21 공주대 의견서)
        }

        public void OnClickLoadButton()
        {
            if (BlockWhileRunning("loading a configuration")) return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Vehicle Config (*.hr2v)|*.hr2v|All files (*.*)|*.*",
                DefaultExt = ".hr2v",
                InitialDirectory = VehicleSaveData.GetDefaultDir("FishingBoat")
            };
            if (dialog.ShowDialog() == true)
                LoadConfig(dialog.FileName);
        }

        public override void SaveConfig() => OnClickSaveButton();

        // 지정 경로의 .hr2v config를 현재 모델에 적용 (Home "Saved Configs"에서도 호출).
        // 설정에 저장된 프로파일 복원. 경로가 없으면 기본 프로파일, 파일이 없거나 못 읽으면 알리고 기본 프로파일(2026-10-05 —
        // 이전에는 경로가 없으면 지금 화면의 프로파일이 그대로 남아 불러온 설정과 실제 실행이 달랐다).
        private void RestoreProfile(string path)
        {
            double[] values = null;
            if (!string.IsNullOrEmpty(path))
            {
                if (File.Exists(path)) values = ProfileFile.ReadForUi(path, ProfileKind.SpeedRatio, quiet: true);
                else System.Windows.MessageBox.Show($"The profile saved in this configuration was not found:\n{path}\n\nThe default profile ({DefaultProfileFile}) is used.",
                                                    "Load", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }
            _lastDriveModePath = values != null ? path : null;
            _uploadedVelocityLines = values;
            UpdateVelocityLineDataSeries();   // null 이면 기본 프로파일을 그린다
        }

        public override void LoadConfig(string path)
        {
            try
            {
                var saveData = VehicleSaveData.Load(path);
                if (!string.IsNullOrEmpty(saveData.VehicleType) && saveData.VehicleType != "FishingBoat")
                {
                    // 다른 모델의 설정(이전에는 이름이 같은 칸만 덮고 "Load complete" 를 띄웠다, 2026-10-05)
                    System.Windows.MessageBox.Show($"This configuration is for another model ({saveData.VehicleType}) and was not loaded.",
                        "Load", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }
                {
                    var loadedDb = VehicleSaveData.DeserializeDatabase(saveData.DatabaseXml);
                    if (loadedDb != null && Database != null)
                    {
                        foreach (var loadedTable in loadedDb.Tables)
                        {
                            var existingTable = Database.Tables.FirstOrDefault(t => t.Name == loadedTable.Name);
                            if (existingTable == null) continue;
                            foreach (var loadedCol in loadedTable.Columns)
                            {
                                var existingCol = existingTable.Columns.FirstOrDefault(c => c.Name == loadedCol.Name);
                                if (existingCol != null) existingCol.Init = loadedCol.Init;
                            }
                        }
                        RaisePropertyChanged(nameof(Database));
                    }
                }
                DesignLayout = saveData.DesignLayout;
                ControlLayout = saveData.ControlLayout;
                RestoreProfile(saveData.DriveModePath);
                UpdateLayoutVisibility();
                MarkResultsChanged();
                System.Windows.MessageBox.Show("Load complete", "Load", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Load failed: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        // 그래프 · 값 표에 올린 변수 이름(CSV 내보내기 창의 [Graph variables] 단추, 12/21 해양대 의견서)
        private List<string> GraphVariableNames()
        {
            var names = new List<string>();
            void AddNames(System.Collections.Generic.IEnumerable<string> src)
            {
                if (src == null) return;
                foreach (var s in src)
                    if (!string.IsNullOrEmpty(s) && !names.Contains(s)) names.Add(s);
            }
            try
            {
                AddNames(ChartViewModel?.ChartYItems);
                AddNames(XYChartViewModel?.ChartXItems); AddNames(XYChartViewModel?.ChartYItems);
                AddNames(YXChartViewModel?.ChartXItems); AddNames(YXChartViewModel?.ChartYItems);
                AddNames(GridViewModel?.GridItems);
            }
            catch { }
            return names;
        }

        public void OnExportCsvButton()
        {
            if (BaseMWModel is GenericPortDllModel model && model.HasRecordedData)
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                    DefaultExt = ".csv",
                    FileName = "FishingBoat_Result",
                    InitialDirectory = HoRang2Sea.Models.GenericPortDllModel.LastExportDirectory
                };
                if (dialog.ShowDialog() == true)
                {
                    HoRang2Sea.Models.GenericPortDllModel.LastExportDirectory = System.IO.Path.GetDirectoryName(dialog.FileName) ?? HoRang2Sea.Models.GenericPortDllModel.LastExportDirectory;
                    var optsDlg = new HoRang2Sea.Views.CsvExportOptionsDialog(model.RecordedStepCount, model.RecordedHeaders.ToList(), model.RunRecordInterval, GraphVariableNames(),
                        model.ResultsOutdated ? "The inputs were changed after this run. The CSV contains the results of the last run; the _info.txt file next to it describes that run." : null)
                    {
                        Owner = System.Windows.Application.Current?.MainWindow
                    };
                    if (optsDlg.ShowDialog() != true) return;
                    var __exPath = dialog.FileName; var __exSi = optsDlg.StepInterval; var __exSs = optsDlg.StartStep; var __exEs = optsDlg.EndStep; var __exVars = optsDlg.SelectedVariables;
                    var __exDisp = System.Windows.Application.Current?.Dispatcher;
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        try
                        {
                            model.ExportToCsv(__exPath, __exSi, __exSs, __exEs, __exVars);
                            __exDisp?.Invoke(() => System.Windows.MessageBox.Show("CSV export complete" + (model.LastExportInfoPath != null ? "\n\nThe run conditions (inputs, profile, units) were saved next to it:\n" + System.IO.Path.GetFileName(model.LastExportInfoPath) : ""), "Export", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information));
                        }
                        catch (System.Exception __exEx)
                        {
                            __exDisp?.Invoke(() => System.Windows.MessageBox.Show($"CSV export failed: {__exEx.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error));
                        }
                    });
                }
            }
            else
            {
                System.Windows.MessageBox.Show("No data to export. Please run the simulation first.", "Export", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }
        }

        // 그리드 업데이트를 위한 이벤트 핸들러
        private void Udp_GridUpdate(object sender, HoRang2Sea.Services.DataReceivedEventArgs e)
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (GridViewModel == null || GridViewModel.listsource == null) return;

                    if (BaseMWModel is FishingBoatMW FishingBoatMW)
                    {
                        foreach (var gridItem in GridViewModel.listsource.ToList())
                        {
                            var data = FishingBoatMW.FishingBoatMWOuts.FirstOrDefault(d => d.Name == gridItem.Name);
                            if (data != null)
                            {
                                gridItem.UpdateInternal(data.Value);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Udp_GridUpdate 오류: {ex.Message}");
                }
            }));
        }

        // 차트 업데이트를 위한 이벤트 핸들러
        private void Udp_ChartUpdate(object sender, HoRang2Sea.Services.DataReceivedEventArgs e)
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                ChartUpdate();
            }));
        }

        // 차트 업데이트 메서드
        public void ChartUpdate()
        {
            try
            {
                if (ChartViewModel != null)
                {
                    ChartViewModel.ChartUpdate();
                }

                if (XYChartViewModel != null)
                {
                    XYChartViewModel.ChartUpdate(); YXChartViewModel?.ChartUpdate();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"ChartUpdate 오류: {ex.Message}");
            }
        }

    }
}