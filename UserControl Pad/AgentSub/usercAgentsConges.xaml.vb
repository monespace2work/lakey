Public Class usercAgentsConges


    Private Sub SubmitSearch() Handles BtnAgentListeSearch.SearchRequested
        FilterSearchRows(TryCast(DgAgentConge.ItemsSource, System.Data.DataView), BtnAgentListeSearch.Text)
    End Sub
End Class
