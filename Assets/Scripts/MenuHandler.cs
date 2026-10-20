using UnityEngine;
using UnityEngine.SceneManagement;

public class MenuHandler : MonoBehaviour
{
    private string hike_slc = "";
    private string equipment_slc = "";
    private string locomotion_slc = "";
    public void LoadScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return;
        Cursor.visible = false;
        SceneManager.LoadScene(sceneName);
    }

    public void ChooseSceneEquipment(string equipement)
    {
        equipment_slc = equipement;
    }

    public void ChooseSceneLocation(string hike)
    {
        hike_slc = hike;
    }

    public void ChooseSceneLocomotion(string locomotion)
    {
        locomotion_slc = locomotion;
    }

    public void StartSceneHike()
    {
        LoadScene(ChooseScene());
    }

    private string ChooseScene()
    {
        if (string.IsNullOrEmpty(hike_slc) || string.IsNullOrEmpty(equipment_slc) || string.IsNullOrEmpty(locomotion_slc))
        {
            return "";
        }

        switch (hike_slc)
        {
            case "SLourenco":
                if (equipment_slc == "Kave")
                {
                    if (locomotion_slc == "non_walk")
                    {
                        return "S Louren\u00e7o Non Walk";
                    } 
                    else
                    {
                        return "S Louren\u00e7o Walk in Place";
                    }
                }else
                {
                    if (locomotion_slc == "non_walk")
                    {
                        return "Sao_Louren\u00e7o_HMD";
                    }
                    else
                    {
                        return "S Louren\u00e7o Walk in Place HMD";
                    }
                }
                break;
            case "CaldeiraoVerde":
                if (equipment_slc == "Kave")
                {
                    if (locomotion_slc == "non_walk")
                    {
                        return "Caldeirao Verde Non Walk";
                    }
                    else
                    {
                        return "Caldeirao Verde Walk in Place";
                    }
                }
                else
                {
                    if (locomotion_slc == "non_walk")
                    {
                        return "Caldeirao_Verde_HMD";
                    }
                    else
                    {
                        return "Caldeirao Verde Walk in Place HMD";
                    }
                }
                break;
            case "Pico":
                if (equipment_slc == "Kave")
                {
                    if (locomotion_slc == "non_walk")
                    {
                        return "Pico Areeiro - Ruivo Non Walk";
                    }
                    else
                    {
                        return "Pico Areeiro - Ruivo Walk in Place";
                    }
                }
                else
                {
                    if (locomotion_slc == "non_walk")
                    {
                        return "Pico_Areeiro_Ruivo_HMD";
                    }
                    else
                    {
                        return "Pico Areeiro - Ruivo Walk in Place HMD";
                    }
                }
                break;
            case "25Fontes":
                if (equipment_slc == "Kave")
                {
                    if (locomotion_slc == "non_walk")
                    {
                        return "25 Fontes Non Walk";
                    }
                    else
                    {
                        return "25 Fontes Walk In Place";
                    }
                }
                else
                {
                    if (locomotion_slc == "non_walk")
                    {
                        return "25_Fontes_HMD";
                    }
                    else
                    {
                        return "25 Fontes Walk In Place HMD";
                    }
                }
                break;
            default:
                return "";
                break;
        }
        return "";
    }
}
