import { createRouter,createWebHistory } from 'vue-router'

import HomeView from '@/views/HomeView.vue'
import LibraryView from '@/views/LibraryView.vue'
import ReaderView from '@/views/ReaderView.vue'

const router =
createRouter(
{
    history:createWebHistory(),

    routes:
    [
        {
            path:'/',
            component:HomeView
        },

        {
            path:'/library',
            component:LibraryView
        },

        {
            path:'/reader/:id',
            component:ReaderView
        }
    ]
})

export default router