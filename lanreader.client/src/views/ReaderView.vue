<script setup lang="ts">
import { ref, computed, onMounted } from 'vue'
import { useRoute } from 'vue-router'
// 目录面板显示控制
interface OutlineInfo {
    page: number
    title: string
}

interface CommentInfo{
    page?: number
    id: number
    comment: string
}

const route = useRoute()

const bookId = Number(route.params.id)
// 页面评论
const comment = ref<CommentInfo>({id : 0, comment : ""})
const addCommentLoading = ref(false)
// 控制返回到顶部
const scrollRef = ref<HTMLElement | null>(null)
// 当前页 / 总页数
const currentPage = ref(1)
const totalPages = ref(0) // 👉 你后端可以返回真实值
// 控制图像加载时间
const ready = ref(false)

const showOutlineToc = ref(false);
const tocOutlineList = ref<OutlineInfo[]>([]);

const showCommentToc = ref(false);
const tocCommentList = ref<CommentInfo[]>([]);
const loadingCommentTop = ref(false)
const loadingCommentBottom = ref(false)
const hasMoreCommentTop = ref(true)
const hasMoreCommentBottom = ref(true)

const enabledDarkMode = ref(false)

async function loadTotalPages() {
    const count = await fetch(`/api/book/${bookId}/count`)

    const countText = await count.text()
    totalPages.value = Number(countText) || 1

    const last = await fetch(`/api/book/${bookId}/last`)

    const lastText = await last.text()
    currentPage.value = Number(lastText) || 1
}

async function loadEnabledDarkMode(){
    const response = await fetch(`/api/book/${bookId}/page/${currentPage.value}/enabledDark`)
    enabledDarkMode.value = Number(await response.text()) == 1 ? true : false
}

async function resetScroll() {
    if (scrollRef.value) {
        scrollRef.value.scrollTop = 0
    }
}

onMounted(async () => {
    await loadTotalPages()
    await loadEnabledDarkMode()
    ready.value = true
    await loadComments()
})

// 图片 key（用于强制刷新）
const imgKey = ref(Date.now())

// 图片地址
const imgUrl = computed(() =>
    `/api/book/${bookId}/page/${currentPage.value}?t=${imgKey.value}`
)

// 上一页
async function prevPage() {
    if (currentPage.value > 1) {
        currentPage.value--
        await resetScroll()
    }
}

// 下一页
async function nextPage() {
    if (currentPage.value < totalPages.value) {
        currentPage.value++
        await resetScroll()
    }
}

// 输入跳转
function jumpPage() {
    if (currentPage.value < 1) currentPage.value = 1
    if (currentPage.value > totalPages.value)
        currentPage.value = totalPages.value
}

// 显示页面文本
const tocPageText = ref("")
const showPageTextToc = ref(false);
async function togglePageTextToc()
{
    showPageTextToc.value = !showPageTextToc.value;
    if(showPageTextToc.value)
    {
        const response = await fetch(`/api/book/${bookId}/page/${currentPage.value}/text`)
        tocPageText.value = await response.text()
    }
}

async function textPage() {
    if (currentPage.value > 1) {
        currentPage.value--
        await resetScroll()
    }
}

// 添加页面评论
async function addComment() {

    //评论字符串为空则不添加
    if (!comment.value?.comment.trim()) return

    addCommentLoading.value = true
    try {
        const response = await fetch(`/api/book/${bookId}/page/${comment.value.page ?? currentPage.value}/addComment/${comment.value.id}`, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json'
            },
            body: JSON.stringify({
                comment: comment.value.comment
            })
        })

        if (!response.ok) {
            const msg = await response.text()
            alert('添加失败: ' + msg)
            return
        }

    } finally {
        addCommentLoading.value = false
    }

    //重置comment状态
    comment.value = {id : 0, comment : ""}
}

async function toggleOutlineToc() {
    showOutlineToc.value = !showOutlineToc.value;
    if(showOutlineToc.value)
    {
        const response = await fetch(`/api/book/${bookId}/outlines`)
        tocOutlineList.value = await response.json()
    }
}

async function outlineGoToPage(page: number) {
    if (page <= totalPages.value)
    {
        currentPage.value = page;
        showOutlineToc.value = false;
        await resetScroll()
    }
}

async function toggleCommentToc() {
    showCommentToc.value = !showCommentToc.value;
    if(showCommentToc.value)
    {
        await loadComments()

        //重置上下加载，因为打开列表优先只显示本页评论
        await hasMoreCommentBefore()
        await hasMoreCommentAfter()
    }
}

//重新编辑已存在的评论
async function editComment(item:CommentInfo) {
    comment.value = item
    toggleCommentToc()
}

//加载评论列表
async function loadComments(mode: number = 0, top:number = 0, bottom:number = 0){
    const response = await fetch(`/api/book/${bookId}/page/${currentPage.value}/comments?mode=${mode}&top=${top}&bottom=${bottom}`)
    tocCommentList.value = await response.json()
}

async function hasMoreCommentBefore(){
    const list = Array.isArray(tocCommentList.value) ? tocCommentList.value : []
    const response = await fetch(`/api/book/${bookId}/page/${list?.at(0)?.page ?? currentPage.value}/comments/hasMoreBefore`)
    hasMoreCommentTop.value = await response.json()
}

async function hasMoreCommentAfter(){
    const list = Array.isArray(tocCommentList.value) ? tocCommentList.value : []
    const response = await fetch(`/api/book/${bookId}/page/${list?.at(list.length - 1)?.page ?? currentPage.value}/comments/hasMoreAfter`)
    hasMoreCommentBottom.value = await response.json()
}

async function loadMoreTop() {
    loadingCommentTop.value = true

    try {

        await hasMoreCommentBefore()

        if (hasMoreCommentTop.value == false) {
            return
        }

        const list = Array.isArray(tocCommentList.value) ? tocCommentList.value : []
        const comments = await loadComments(-1, list?.at(0)?.page, list?.at(list.length -1)?.page)

        await hasMoreCommentBefore()

    } finally {
        loadingCommentTop.value = false
    }
}

async function loadMoreBottom() {
    loadingCommentBottom.value = true

    try {
        await hasMoreCommentAfter()

        if(hasMoreCommentBottom.value == false)
        {
            return
        }

        const list = Array.isArray(tocCommentList.value) ? tocCommentList.value : []
        const comments = await loadComments(1, list?.at(0)?.page, list?.at(list.length -1)?.page)

        await hasMoreCommentAfter()

    } finally {
        loadingCommentBottom.value = false
    }
}

async function updateDarkMode() {

    try {
        const response = await fetch(`/api/book/${bookId}/page/${currentPage.value}/enabledDark`, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json'
            },
            body: JSON.stringify({
                enabledDark: enabledDarkMode.value
            })
        })

        if (!response.ok) {
            const msg = await response.text()
            alert('保存失败: ' + msg)
            return
        }
    } finally {
    }
}
</script>

<template>
    <div class="page-container">
        <div class="scrollpage"  ref="scrollRef">
            <!-- 顶部工具栏 -->
            <div class="bar top-bar">
                <button @click="prevPage">← 上一页</button>

                <div class="center">
                    <input
                        v-model.number="currentPage"
                        class="page-input"
                    />
                    <span>/ {{ totalPages }}</span>

                    <label>
                        <input type="checkbox" v-model="enabledDarkMode" @change="updateDarkMode" />
                    </label>
                </div>

                <button @click="nextPage">下一页 →</button>
            </div>

            <!-- 图片 -->
            <div class="viewer">
                <img v-if="ready" :src="imgUrl" />
            </div>

            <!-- 底部评论行 -->
            <div style="display:flex; gap:10px; padding: 8px; margin-bottom:15px;">
                <input
                    v-model="comment.comment"
                    placeholder="输入评论..."
                    style="flex:1; padding:6px;"
                />

                <button
                    @click="addComment"
                    :disabled="addCommentLoading"
                >
                    {{ addCommentLoading ? '添加中...' : '添加评论' }}
                </button>
            </div>
            <!-- 底部工具栏（同顶部） -->
            <div class="bar bottom-bar">
                <button @click="prevPage">← 上一页</button>
                <button @click="togglePageTextToc">文本</button>

                <button @click="toggleCommentToc">
                    评论[{{tocCommentList.length}}]
                </button>
                <button @click="toggleOutlineToc">
                    目录
                </button>

                <button @click="nextPage">下一页 →</button>
            </div>

            <!-- 目录面板 -->
            <transition name="slide-up">
                <div v-if="showOutlineToc" class="toc-panel">
                    <div class="toc-item" 
                         v-for="(item, index) in tocOutlineList" 
                         :key="index"
                         @click="outlineGoToPage(item.page)">
                        <span class="toc-title">{{ item.title }}</span>

                        <span class="toc-page">
                            {{ item.page }}
                        </span>
                    </div>
                </div>
            </transition>

            <!-- Comment面板 -->
            <transition name="slide-up">
                <div v-if="showCommentToc" class="toc-panel">
                     <!-- 顶部加载状态 -->
                    <div class="comment-loading" v-if="hasMoreCommentTop" @click="loadMoreTop">
                        加载更早的页评论...
                    </div>
                    <div class="toc-item" 
                         v-for="(item, index) in tocCommentList" 
                         :key="index"
                         @click="editComment(item)">
                        <span class="toc-comment">{{ item.comment }}</span>

                        <span class="toc-page">
                            {{ item.page }}
                        </span>
                    </div>
                    <!-- 底部加载状态 -->
                    <div class="comment-loading" v-if="hasMoreCommentBottom" @click="loadMoreBottom">
                        加载后面的页评论...
                    </div>
                </div>
            </transition>

            <!-- 文本面板 -->
            <transition name="slide-up">
                <div v-if="showPageTextToc" class="toc-panel">
                    <div class="toc-item">
                        <div class="toc-comment">{{ tocPageText }}</div>
                    </div>
                </div>
            </transition>
        </div>
    </div>
</template>

<style scoped>
.page-container {
    position: fixed;
    inset: 0;
    display: flex;
    flex-direction: column;

}

.scrollpage {
    width: 100%;
    display: flex;
    flex-direction: column;
    overflow: auto;        /* ⭐ 允许滚动 */
}

.bar {
    width: 100%;
    display: flex;
    align-items: center;
    justify-content: space-between;
    padding: 8px;
    background: #f5f5f5;
}

.center {
    display: flex;
    align-items: center;
    gap: 6px;
}

.page-input {
    width: 60px;
    text-align: center;
}

.viewer {
    display: flex;
    justify-content: center;
    padding: 10px;
    width: 100%; 
    height: auto;
}

.viewer img {
    width: 100%; /* ⭐ 关键：等于屏幕宽度 */
    height: auto;
    object-fit: contain;
}

/* 目录面板样式 */
.toc-panel {
    position: absolute;
    bottom: 60px; /* 高度留给底部工具栏 */
    left: 0;
    right: 0;
    max-height: 300px;
    background: #fff;
    border-top: 1px solid #ccc;
    overflow-y: auto;
    box-shadow: 0 -2px 8px rgba(0,0,0,0.15);
    z-index: 10;
}

.toc-item {
    display: flex;
    justify-content: space-between;
    align-items: center;

    padding: 10px;
    border-bottom: 1px solid #eee;
    cursor: pointer;
}

.toc-item:hover {
    background: #f0f0f0;
}

/* 弹出动画 */
.slide-up-enter-active, .slide-up-leave-active {
  transition: all 0.3s;
}
.slide-up-enter-from, .slide-up-leave-to {
  transform: translateY(100%);
  opacity: 0;
}

.toc-title {
    flex: 1;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
    color: #888;
}

.toc-page {
    flex-shrink: 0;
    margin-left: 12px;

    color: #888;
    font-size: 0.9em;
}

.toc-comment {
    flex: 1;
    min-width: 0;               /* ← 关键！允许在 flex 中换行/收缩 */
    white-space: pre-wrap;;
    word-break: break-word;
    overflow-wrap: anywhere;
    color: #888;
}

.comment-item {
  padding: 8px 12px;
  margin: 4px 0;
  border-radius: 8px;
  background: var(--comment-bg, #f3f4f6);
  line-height: 1.6;
}
.comment-loading,
.comment-end {
  display: flex;
  flex-direction: column;
  align-items: center; /* 水平居中 */
}
</style>