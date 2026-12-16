using UnityEngine;
using UnityEngine.SceneManagement; // Necessário para gerenciar cenas

public class ReiniciarCena : MonoBehaviour
{
    // Função pública para ser chamada pelo botão da UI
    public void Reiniciar()
    {
        // Pega o nome da cena atual e carrega ela novamente
        Scene cenaAtual = SceneManager.GetActiveScene();
        SceneManager.LoadScene(cenaAtual.name);
        
        // Garante que o tempo volte ao normal caso o jogo estivesse pausado
        Time.timeScale = 1f; 
    }
}