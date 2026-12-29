Public Class SearchBox
    Inherits TextBox

    Public Event SearchRequested()
    Private WithEvents searchButton As Button

    Public Overrides Sub OnApplyTemplate()
        MyBase.OnApplyTemplate()
        searchButton = TryCast(GetTemplateChild("PART_SearchButton"), Button)
    End Sub

    Private Sub SubmitSearch() Handles searchButton.Click
        RaiseEvent SearchRequested()
    End Sub

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        If e.Key = Key.Enter Then
            e.Handled = True
            SubmitSearch()
            Return
        End If
        MyBase.OnKeyDown(e)
    End Sub
End Class
