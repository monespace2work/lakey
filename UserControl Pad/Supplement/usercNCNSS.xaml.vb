Imports System.Data
Imports System.Windows.Threading
Imports System.Windows.Media.Animation
Public Class usercNCNSS
    Dim inputTimer As DispatcherTimer
    Dim iConnxStr As String
    Dim iCbxNsecu As New ComboBox
    Private agentData As DataTable
    Private Sub UserControl_Loaded(sender As Object, e As RoutedEventArgs)
        elpStatus.Visibility = Visibility.Visible
        DbPathGeneral = (PaphBackUp())
        iConnxStr = $"Data Source={DbPath};Version=3;"

        Initilisation()

        inputTimer = New DispatcherTimer()
        inputTimer.Interval = TimeSpan.FromSeconds(3)
        AddHandler inputTimer.Tick, AddressOf OnInputTimerElapsed
        elpStatus.Visibility = Visibility.Collapsed

    End Sub
    Sub Initilisation()
        Dim istr As String = " select a.NomPrenoms,a.NumMatr, a.Nsecu,  a.Contacts,a.Actif from agents a "
        istr += " order by a.Actif desc, a.NomPrenoms "
        agentData = LoadDataTable(istr)
        ApplyActifFilter()
        If Not FilmyCbx("select a.NomPrenoms from agents a order by a.Actif desc, a.NomPrenoms, a.NumMatr ", cbxAgent) Then cbxAgent.Items.Clear()
        If Not FilmyCbx("select a.Nsecu from agents a", iCbxNsecu) Then iCbxNsecu.Items.Clear()
        btnValidNewData.Visibility = Visibility.Collapsed
        'MsgBox(iCbxNsecu.Items.Item(0))
        'select a.Banque||a.NumCompte from agents a where a.Banque not like'' and a.NumCompte not like'' order by a.Banque 
    End Sub

    Private Sub UpdateCNSSCounts(agentView As DataView)
        Dim withNumber As Integer = 0
        Dim withoutNumber As Integer = 0
        For Each row As DataRowView In agentView
            If row.Row.IsNull("Nsecu") Then Continue For
            If Convert.ToString(row("Nsecu")) = "" Then
                withoutNumber += 1
            Else
                withNumber += 1
            End If
        Next

        tblNbcnss.Text = "Agents affichés : " & agentView.Count &
                         " | avec un N° CNSS : " & withNumber &
                         " | sans un N° CNSS : " & withoutNumber
    End Sub

    Private Sub ApplyActifFilter()
        If agentData Is Nothing Then Return

        Dim agentView As DataView = agentData.DefaultView
        agentView.RowFilter = BuildStatusRowFilter(
            "Actif",
            ckbxShowActive.IsChecked.GetValueOrDefault(),
            ckbxShowInactive.IsChecked.GetValueOrDefault())
        Dgcnss.ItemsSource = agentView
        UpdateCNSSCounts(agentView)
    End Sub

    Private Sub DisplayStatus_CheckedChanged(sender As Object, e As RoutedEventArgs) _
        Handles ckbxShowActive.Checked, ckbxShowActive.Unchecked,
                ckbxShowInactive.Checked, ckbxShowInactive.Unchecked
        ApplyActifFilter()
    End Sub

    Private Sub OnInputTimerElapsed(sender As Object, e As EventArgs)
        inputTimer.Stop()
        Dispatcher.Invoke(Sub() SearchNumCNSS(BtnAgentListeSearch.Text))
    End Sub
    Sub SearchNumCNSS(KeyWord As String)
        elpStatus.Visibility = Visibility.Visible

        Dim istr As String = " select a.NomPrenoms,a.NumMatr, a.Nsecu,  a.Contacts,a.Actif from agents a "
        If Not String.IsNullOrWhiteSpace(KeyWord) AndAlso KeyWord <> "*" AndAlso KeyWord <> "%" Then
            istr &= " where (a.NomPrenoms like '%" & KeyWord & "%' "
            istr &= " or a.Nsecu like '%" & KeyWord & "%' "
            istr &= " or a.NumMatr like '%" & KeyWord & "%' "
            istr &= " or a.Contacts like '%" & KeyWord & "%' )"
        End If
        istr += " order by a.Actif desc, a.NomPrenoms "
        agentData = LoadDataTable(istr)
        ApplyActifFilter()

        elpStatus.Visibility = Visibility.Collapsed

    End Sub
    Sub resetvalues()
        cbxAgent.SelectedIndex = -1
        cbxMatric.SelectedIndex = -1
        tbxFontion.Text = ""
        tbxSite.Text = ""
        tbxContact.Text = ""
        tbxNumSecu.Text = ""
    End Sub

    Private Sub BtnAgentListeSearch_KeyDown(sender As Object, e As KeyEventArgs) Handles BtnAgentListeSearch.KeyDown
        If e.Key = Key.Enter Then
            inputTimer.Stop()
            SearchNumCNSS(BtnAgentListeSearch.Text)
        End If

    End Sub

    Private Sub cbxAgent_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbxAgent.SelectionChanged
        If cbxAgent.SelectedIndex >= 0 Then
            If FilmyCbx($"select a.NumMatr from agents a where a.NomPrenoms ='{Apost(cbxAgent.SelectedItem)}' order by a.NumMatr ", cbxMatric) AndAlso cbxMatric.Items.Count >= 1 Then
                cbxMatric.SelectedIndex = 0
            End If
        End If
    End Sub

    Private Sub cbxMatric_SelectionChanged(sender As Object, e As SelectionChangedEventArgs) Handles cbxMatric.SelectionChanged
        If cbxMatric.SelectedIndex >= 0 Then
            Dim Istr As String = $"select a.Fonction, f.SiteAffect,a.Contacts,a.Nsecu from agents a join affectation f on a.NomPrenoms=f.AgentAffect where a.NumMatr ='{cbxMatric.SelectedItem}' order by f.FinAffect desc limit 1"
            Try
                Using iconxx As New Data.SQLite.SQLiteConnection("Data Source=C:\LkyRess\ManA.sqlite;Version=3;")
                    iconxx.Open()
                    Using icmdd As New Data.SQLite.SQLiteCommand(Istr, iconxx)
                        Dim iReader As Data.SQLite.SQLiteDataReader = icmdd.ExecuteReader
                        'cbxBank.SelectedIndex = -1
                        tbxNumSecu.Text = ""
                        'iFormLoaded = False
                        While iReader.Read
                            If Not IsDBNull(iReader(0)) Then tbxFontion.Text = iReader(0)
                            If Not IsDBNull(iReader(1)) Then tbxSite.Text = iReader(1)
                            If Not IsDBNull(iReader(2)) Then tbxContact.Text = iReader(2)
                            'If Not IsDBNull(iReader(3)) Then cbxBank.SelectedItem = iReader(3)
                            If Not IsDBNull(iReader(3)) Then tbxNumSecu.Text = iReader(3)
                        End While
                    End Using
                End Using

            Catch ex As Exception
                MsgBox(ex.Message)
            End Try
            'iFormLoaded = True
            'ActivValidBtn()
        End If

    End Sub

    Private Sub Dgcnss_MouseDoubleClick(sender As Object, e As MouseButtonEventArgs) Handles Dgcnss.MouseDoubleClick
        Dim rowView As Data.DataRowView = TryCast(Dgcnss.CurrentItem, Data.DataRowView)
        expEditor.IsExpanded = True
        LoadRowItems(rowView)
    End Sub
    Sub LoadRowItems(rowView As Data.DataRowView)
        If rowView IsNot Nothing AndAlso rowView.Row.ItemArray.Length > 1 Then
            If Not IsNothing(rowView.Row.ItemArray(0).ToString) Then
                cbxAgent.SelectedItem = rowView.Row.ItemArray(0).ToString
                cbxMatric.SelectedItem = rowView.Row.ItemArray(1).ToString
                'tbxFontion.Text = rowView.Row.ItemArray(2).ToString
                'tbxSite.Text = rowView.Row.ItemArray(3).ToString
                'tbxContact.Text = rowView.Row.ItemArray(4).ToString
                'cbxBank.SelectedItem = rowView.Row.ItemArray(5).ToString
                'tbxNumCompt.Text = rowView.Row.ItemArray(6).ToString
                'CasValidation = 1
                btnValidNewData.Content = "MODIFIER"
            Else
                'CasValidation = 0
                btnValidNewData.Content = "AJOUTER"
            End If
        End If

        'MsgBox(iRIB)

        ActivValidBtn()
        'AfficheProfilUser()

    End Sub
    Sub ActivValidBtn()
        If cbxAgent.SelectedIndex >= 0 AndAlso cbxMatric.SelectedIndex >= 0 AndAlso iCbxNsecu.Items.Count > 0 Then
            If tbxNumSecu.Text.Trim.Length = 0 Then
                btnValidNewData.Visibility = Visibility.Visible
            ElseIf iCbxNsecu.Items.Contains(tbxNumSecu.Text.Trim) Or tbxNumSecu.Text.Trim.Length <= 5 Then
                btnValidNewData.Visibility = Visibility.Collapsed
            Else
                btnValidNewData.Visibility = Visibility.Visible
            End If
        Else
            btnValidNewData.Visibility = Visibility.Collapsed
        End If
        AfficheProfilUser()
    End Sub
    Sub AfficheProfilUser()
        If Not CanAddDataOrdinary Then
            btnValidNewData.Visibility = Visibility.Collapsed
        End If
        If Not CanModifyDataOrdinary Then
            btnValidNewData.Visibility = Visibility.Collapsed
        End If
    End Sub

    Private Sub tbxNumSecu_TextChanged(sender As Object, e As TextChangedEventArgs) Handles tbxNumSecu.TextChanged
        ActivValidBtn()
    End Sub

    Private Sub btnCancel_Click(sender As Object, e As RoutedEventArgs) Handles btnCancel.Click
        resetvalues()
    End Sub

    Private Sub btnValidNewData_Click(sender As Object, e As RoutedEventArgs) Handles btnValidNewData.Click
        If MessageBox.Show("Modifier ce Numéro ?", "MODIFICATION...", MessageBoxButton.YesNo, MessageBoxImage.Question) = MessageBoxResult.Yes Then
            Dim iStr As String = ""
            iStr = "update agents  set "
            iStr &= $" Nsecu='{ Apost(tbxNumSecu.Text.Trim)}', OpTime='{Now.ToString("yyyy-MM-dd HH:mm:ss")}' where NumMatr='{Apost(cbxMatric.SelectedItem)}'"
            If SaveNewData(iStr, iConnxStr) Then
                Joper("Modif Num CNSS de " & cbxAgent.SelectedItem, iConnxStr)
                MsgBox("MODIFICATION réalisée avec succès")
                Initilisation()
                resetvalues()
            Else
                ShowTempMsg("Echec d'enregistrement " & iStr)
            End If
        End If

    End Sub

    Private Async Sub btnExportExcel_Click(sender As Object, e As RoutedEventArgs) Handles btnExportExcel.Click
        StartExportProgress()
        Try
            Await Task.Delay(100)
            ExportDGtoExcel(Dgcnss, "Informations_CNSS", "Numéros CNSS des agents")
        Finally
            StopExportProgress()
        End Try
    End Sub

    Private Sub StartExportProgress()
        btnExportExcel.IsEnabled = False
        stpExportProgress.Visibility = Visibility.Visible
        Dim storyboard = TryCast(Resources("ExportProgressStoryboard"), Storyboard)
        storyboard?.Begin(stpExportProgress, True)
    End Sub

    Private Sub StopExportProgress()
        Dim storyboard = TryCast(Resources("ExportProgressStoryboard"), Storyboard)
        storyboard?.Stop(stpExportProgress)
        stpExportProgress.Visibility = Visibility.Collapsed
        btnExportExcel.IsEnabled = True
    End Sub

End Class
